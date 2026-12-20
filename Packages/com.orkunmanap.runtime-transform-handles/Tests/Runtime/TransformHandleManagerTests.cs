using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TransformHandles.Tests
{
    public class TransformHandleManagerTests
    {
        private TransformHandleManager _manager;
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            var cameraGo = NewObject("Main Camera");
            var camera = cameraGo.AddComponent<Camera>();
            camera.tag = "MainCamera";

            _manager = TransformHandleManager.Instance;
            _manager.MainCamera = camera;
            _manager.DestroyAllHandles();
        }

        [TearDown]
        public void TearDown()
        {
            if (_manager != null)
            {
                _manager.DestroyAllHandles();
                Object.DestroyImmediate(_manager.gameObject);
                _manager = null;
            }

            foreach (var go in _spawned)
            {
                if (go != null) Object.DestroyImmediate(go);
            }

            _spawned.Clear();
        }

        private GameObject NewObject(string name, Vector3 position = default)
        {
            var go = new GameObject(name) { transform = { position = position } };
            _spawned.Add(go);
            return go;
        }

        [Test]
        public void CreateHandle_returns_handle_for_single_target()
        {
            var target = NewObject("target").transform;
            var handle = _manager.CreateHandle(target);

            Assert.IsNotNull(handle);
            Assert.IsNotNull(handle.Pivot, "handle.Pivot is the manipulation pivot (ghost), not the user object");
            Assert.AreNotSame(target, handle.Pivot);
        }

        [Test]
        public void Targets_contains_the_manipulated_object_and_Pivot_is_separate()
        {
            var target = NewObject("target").transform;
            var handle = _manager.CreateHandle(target);

            CollectionAssert.Contains(handle.Targets, target, "Targets must expose the selected object");
            Assert.AreEqual(1, handle.Targets.Count);
            // Pivot is the ghost; the manipulated object is not. (Reference identity, not NUnit
            // collection equality, which is unreliable on UnityEngine.Object's fake-null operator.)
            Assert.AreNotSame(target, handle.Pivot, "the pivot is not the manipulated object");
            Assert.IsNotNull(handle.Pivot.GetComponent<Ghost>(), "Pivot is the ghost pivot");
            Assert.IsNull(target.GetComponent<Ghost>(), "the manipulated object is not a ghost");
        }

        [Test]
        public void Targets_reflects_multi_select_membership()
        {
            var a = NewObject("a").transform;
            var b = NewObject("b", new Vector3(2f, 0f, 0f)).transform;
            var handle = _manager.CreateHandleFromList(new List<Transform> { a, b });

            CollectionAssert.AreEquivalent(new[] { a, b }, handle.Targets);
        }

        [Test]
        public void CreateHandle_throws_on_null_target()
        {
            Assert.Throws<ArgumentNullException>(() => _manager.CreateHandle(null));
        }

        [Test]
        public void CreateHandle_returns_null_when_target_already_managed()
        {
            var target = NewObject("target").transform;
            Assert.IsNotNull(_manager.CreateHandle(target));
            Assert.IsNull(_manager.CreateHandle(target));
        }

        [Test]
        public void CreateHandleFromList_creates_one_handle_for_multiple_targets()
        {
            var a = NewObject("a").transform;
            var b = NewObject("b", new Vector3(2f, 0f, 0f)).transform;
            var handle = _manager.CreateHandleFromList(new List<Transform> { a, b });

            Assert.IsNotNull(handle);
            Assert.IsNull(_manager.CreateHandle(a), "members of a multi-select handle are already managed");
            Assert.IsNull(_manager.CreateHandle(b));
        }

        [Test]
        public void CreateHandleFromList_throws_on_null_or_empty_list()
        {
            Assert.Throws<ArgumentNullException>(() => _manager.CreateHandleFromList(null));
            Assert.Throws<ArgumentException>(() => _manager.CreateHandleFromList(new List<Transform>()));
        }

        [Test]
        public void CreateHandleFromList_rolls_back_when_any_target_is_already_managed()
        {
            var existing = NewObject("existing").transform;
            Assert.IsNotNull(_manager.CreateHandle(existing));

            var other = NewObject("other").transform;
            Assert.IsNull(_manager.CreateHandleFromList(new List<Transform> { existing, other }));

            // Existing handle must remain; `other` must still be free to attach.
            Assert.IsNotNull(_manager.CreateHandle(other));
        }

        [Test]
        public void AddTarget_adds_second_object_to_existing_handle()
        {
            var a = NewObject("a").transform;
            var b = NewObject("b", new Vector3(3f, 0f, 0f)).transform;
            var handle = _manager.CreateHandle(a);

            Assert.IsTrue(_manager.AddTarget(b, handle));
        }

        [Test]
        public void AddTarget_returns_false_for_duplicate_target()
        {
            var target = NewObject("target").transform;
            var handle = _manager.CreateHandle(target);
            var other = NewObject("other").transform;
            _manager.CreateHandle(other);

            Assert.IsFalse(_manager.AddTarget(target, handle));
        }

        [Test]
        public void AddTarget_throws_when_handle_is_not_managed()
        {
            var orphanGo = NewObject("orphan");
            orphanGo.SetActive(false);
            var orphan = orphanGo.AddComponent<Handle>();

            Assert.Throws<InvalidOperationException>(() =>
                _manager.AddTarget(NewObject("t").transform, orphan));
        }

        [Test]
        public void RemoveTarget_keeps_handle_when_other_targets_remain()
        {
            var a = NewObject("a").transform;
            var b = NewObject("b").transform;
            var handle = _manager.CreateHandleFromList(new List<Transform> { a, b });

            _manager.RemoveTarget(a, handle);

            Assert.IsNotNull(handle);
            Assert.IsTrue(handle);
        }

        [Test]
        public void RemoveTarget_destroys_handle_when_last_target_is_removed()
        {
            var target = NewObject("target").transform;
            var handle = _manager.CreateHandle(target);

            _manager.RemoveTarget(target, handle);

            Assert.IsFalse(handle);
        }

        [Test]
        public void DestroyAllHandles_allows_targets_to_be_re_registered()
        {
            var a = NewObject("a").transform;
            var b = NewObject("b").transform;
            _manager.CreateHandle(a);
            _manager.CreateHandle(b);

            _manager.DestroyAllHandles();

            Assert.IsNotNull(_manager.CreateHandle(a));
            Assert.IsNotNull(_manager.CreateHandle(b));
        }

        [Test]
        public void ChangeHandleType_and_space_update_handle_state()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);

            TransformHandleManager.ChangeHandleType(handle, HandleType.Rotation);
            _manager.ChangeHandleSpace(handle, Space.World);

            Assert.AreEqual(HandleType.Rotation, handle.Type);
            Assert.AreEqual(Space.World, handle.Space);
        }

        private void PressShortcut(KeyCode pressedKey, params KeyCode[] heldKeys)
        {
            var held = new HashSet<KeyCode>(heldKeys);
            _manager.KeyDownProvider = k => k == pressedKey;
            _manager.KeyHeldProvider = k => held.Contains(k);
            _manager.ProcessKeyboardInput();
            _manager.KeyDownProvider = null;
            _manager.KeyHeldProvider = null;
        }

        [Test]
        public void ShortcutsEnabled_defaults_to_true_and_disabling_blocks_keyboard_shortcuts()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);
            var group = _manager.GetGroup(handle);
            Assert.IsTrue(_manager.ShortcutsEnabled);

            PressShortcut(KeyCode.E);
            Assert.AreEqual(HandleType.Rotation, handle.Type);

            _manager.ShortcutsEnabled = false;
            var spaceBefore = handle.Space;
            var pivotBefore = group.IsOriginOnCenter;

            PressShortcut(KeyCode.W);
            PressShortcut(KeyCode.R);
            PressShortcut(KeyCode.A);
            PressShortcut(KeyCode.X);
            PressShortcut(KeyCode.Z);

            Assert.AreEqual(HandleType.Rotation, handle.Type, "disabled shortcuts must not change handle type");
            Assert.AreEqual(spaceBefore, handle.Space, "disabled shortcuts must not toggle handle space");
            Assert.AreEqual(pivotBefore, group.IsOriginOnCenter, "disabled shortcuts must not toggle pivot mode");
        }

        [Test]
        public void ShortcutsEnabled_override_beats_settings_asset_without_mutating_it()
        {
            var settings = TransformHandleSettings.CreateDefault();
            try
            {
                _manager.Settings = settings;
                var handle = _manager.CreateHandle(NewObject("target").transform);

                Assert.IsTrue(settings.EnableShortcuts);
                Assert.IsTrue(_manager.ShortcutsEnabled);

                _manager.ShortcutsEnabled = false;

                Assert.IsFalse(_manager.ShortcutsEnabled);
                Assert.IsTrue(settings.EnableShortcuts, "runtime override must not mutate the TransformHandleSettings asset");

                PressShortcut(KeyCode.E);
                Assert.AreEqual(HandleType.Position, handle.Type);
            }
            finally
            {
                _manager.Settings = null;
                Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RequiredShortcutModifier_Alt_blocks_bare_keys_and_allows_left_or_right_alt()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);
            var group = _manager.GetGroup(handle);
            var initialSpace = handle.Space;
            var toggledSpace = initialSpace == Space.World ? Space.Self : Space.World;
            _manager.RequiredShortcutModifier = ShortcutModifier.Alt;

            // Bare keys must be ignored while Alt is required.
            PressShortcut(KeyCode.E);
            PressShortcut(KeyCode.R);
            PressShortcut(KeyCode.A);
            PressShortcut(KeyCode.X);
            PressShortcut(KeyCode.Z);
            Assert.AreEqual(HandleType.Position, handle.Type);
            Assert.AreEqual(initialSpace, handle.Space);
            Assert.IsFalse(group.IsOriginOnCenter);

            // LeftAlt satisfies Alt.
            PressShortcut(KeyCode.E, KeyCode.LeftAlt);
            Assert.AreEqual(HandleType.Rotation, handle.Type);

            // RightAlt satisfies Alt.
            PressShortcut(KeyCode.R, KeyCode.RightAlt);
            Assert.AreEqual(HandleType.Scale, handle.Type);

            PressShortcut(KeyCode.W, KeyCode.LeftAlt);
            Assert.AreEqual(HandleType.Position, handle.Type);

            PressShortcut(KeyCode.X, KeyCode.LeftAlt);
            Assert.AreEqual(toggledSpace, handle.Space);
        }

        [Test]
        public void RequiredShortcutModifier_Control_Shift_and_combinations_gate_shortcuts()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);

            _manager.RequiredShortcutModifier = ShortcutModifier.Control;
            PressShortcut(KeyCode.E);
            Assert.AreEqual(HandleType.Position, handle.Type);
            PressShortcut(KeyCode.E, KeyCode.LeftControl);
            Assert.AreEqual(HandleType.Rotation, handle.Type);
            PressShortcut(KeyCode.R, KeyCode.RightControl);
            Assert.AreEqual(HandleType.Scale, handle.Type);

            _manager.RequiredShortcutModifier = ShortcutModifier.Shift;
            PressShortcut(KeyCode.A);
            Assert.AreEqual(HandleType.Scale, handle.Type);
            PressShortcut(KeyCode.A, KeyCode.LeftShift);
            Assert.AreEqual(HandleType.All, handle.Type);
            PressShortcut(KeyCode.W, KeyCode.RightShift);
            Assert.AreEqual(HandleType.Position, handle.Type);

            _manager.RequiredShortcutModifier = ShortcutModifier.Alt | ShortcutModifier.Shift;
            PressShortcut(KeyCode.E, KeyCode.LeftAlt);
            Assert.AreEqual(HandleType.Position, handle.Type, "only Alt held must not satisfy Alt | Shift");
            PressShortcut(KeyCode.E, KeyCode.LeftShift);
            Assert.AreEqual(HandleType.Position, handle.Type, "only Shift held must not satisfy Alt | Shift");
            PressShortcut(KeyCode.E, KeyCode.LeftAlt, KeyCode.RightShift);
            Assert.AreEqual(HandleType.Rotation, handle.Type);
        }

        [Test]
        public void Key_remapping_responds_to_new_key_and_ignores_old_key_without_mutating_settings()
        {
            var settings = TransformHandleSettings.CreateDefault();
            try
            {
                _manager.Settings = settings;
                var handle = _manager.CreateHandle(NewObject("target").transform);
                var group = _manager.GetGroup(handle);
                var initialSpace = handle.Space;
                var toggledSpace = initialSpace == Space.World ? Space.Self : Space.World;

                _manager.PositionKey = KeyCode.F1;
                _manager.RotationKey = KeyCode.F2;
                _manager.ScaleKey = KeyCode.F3;
                _manager.AllKey = KeyCode.F4;
                _manager.SpaceToggleKey = KeyCode.F5;
                _manager.PivotToggleKey = KeyCode.F6;

                // Old default bindings must no longer trigger actions.
                PressShortcut(KeyCode.E);
                PressShortcut(KeyCode.X);
                PressShortcut(KeyCode.Z);
                Assert.AreEqual(HandleType.Position, handle.Type);
                Assert.AreEqual(initialSpace, handle.Space);
                Assert.IsFalse(group.IsOriginOnCenter);

                // New bindings must trigger every action.
                PressShortcut(KeyCode.F2);
                Assert.AreEqual(HandleType.Rotation, handle.Type);
                PressShortcut(KeyCode.F3);
                Assert.AreEqual(HandleType.Scale, handle.Type);
                PressShortcut(KeyCode.F4);
                Assert.AreEqual(HandleType.All, handle.Type);
                PressShortcut(KeyCode.F1);
                Assert.AreEqual(HandleType.Position, handle.Type);
                PressShortcut(KeyCode.F5);
                Assert.AreEqual(toggledSpace, handle.Space);
                PressShortcut(KeyCode.F6);
                Assert.IsTrue(group.IsOriginOnCenter);

                // Settings asset must remain untouched.
                Assert.AreEqual(KeyCode.W, settings.PositionKey);
                Assert.AreEqual(KeyCode.E, settings.RotationKey);
                Assert.AreEqual(KeyCode.R, settings.ScaleKey);
                Assert.AreEqual(KeyCode.A, settings.AllKey);
                Assert.AreEqual(KeyCode.X, settings.SpaceToggleKey);
                Assert.AreEqual(KeyCode.Z, settings.PivotToggleKey);
            }
            finally
            {
                _manager.Settings = null;
                Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void ResetShortcutOverrides_restores_settings_and_serialized_defaults()
        {
            var settings = TransformHandleSettings.CreateDefault();
            try
            {
                _manager.Settings = settings;
                _manager.ShortcutsEnabled = false;
                _manager.RequiredShortcutModifier = ShortcutModifier.Alt;
                _manager.PositionKey = KeyCode.Alpha1;
                _manager.RotationKey = KeyCode.Alpha2;
                _manager.ScaleKey = KeyCode.Alpha3;
                _manager.AllKey = KeyCode.Alpha4;
                _manager.SpaceToggleKey = KeyCode.Alpha5;
                _manager.PivotToggleKey = KeyCode.Alpha6;

                _manager.ResetShortcutOverrides();

                Assert.AreEqual(settings.EnableShortcuts, _manager.ShortcutsEnabled);
                Assert.AreEqual(settings.RequiredShortcutModifier, _manager.RequiredShortcutModifier);
                Assert.AreEqual(settings.PositionKey, _manager.PositionKey);
                Assert.AreEqual(settings.RotationKey, _manager.RotationKey);
                Assert.AreEqual(settings.ScaleKey, _manager.ScaleKey);
                Assert.AreEqual(settings.AllKey, _manager.AllKey);
                Assert.AreEqual(settings.SpaceToggleKey, _manager.SpaceToggleKey);
                Assert.AreEqual(settings.PivotToggleKey, _manager.PivotToggleKey);

                // Also verify fallback to serialized defaults when Settings is null.
                _manager.Settings = null;
                _manager.ShortcutsEnabled = false;
                _manager.RequiredShortcutModifier = ShortcutModifier.Control;
                _manager.PositionKey = KeyCode.F1;

                _manager.ResetShortcutOverrides();

                Assert.IsTrue(_manager.ShortcutsEnabled);
                Assert.AreEqual(ShortcutModifier.None, _manager.RequiredShortcutModifier);
                Assert.AreEqual(KeyCode.W, _manager.PositionKey);
                Assert.AreEqual(KeyCode.E, _manager.RotationKey);
                Assert.AreEqual(KeyCode.R, _manager.ScaleKey);
                Assert.AreEqual(KeyCode.A, _manager.AllKey);
                Assert.AreEqual(KeyCode.X, _manager.SpaceToggleKey);
                Assert.AreEqual(KeyCode.Z, _manager.PivotToggleKey);
            }
            finally
            {
                _manager.Settings = null;
                Object.DestroyImmediate(settings);
            }
        }
    }
}
