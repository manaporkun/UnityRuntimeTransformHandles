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

        [Test]
        public void NudgePosition_uses_default_step_and_respects_direction()
        {
            var target = NewObject("target", Vector3.zero).transform;
            var handle = _manager.CreateHandle(target);
            _manager.ChangeHandleSpace(handle, Space.World);

            Assert.IsTrue(_manager.NudgePosition(handle, HandleAxes.X, 1f));
            Assert.That(target.position.x, Is.EqualTo(TransformHandleManager.DefaultPositionNudgeStep).Within(1e-4f));

            Assert.IsTrue(_manager.NudgePosition(handle, HandleAxes.X, -2f));
            Assert.That(target.position.x, Is.EqualTo(-TransformHandleManager.DefaultPositionNudgeStep).Within(1e-4f));
        }

        [Test]
        public void NudgePosition_uses_PositionSnap_when_nonzero()
        {
            var target = NewObject("target", Vector3.zero).transform;
            var handle = _manager.CreateHandle(target);
            _manager.ChangeHandleSpace(handle, Space.World);
            handle.PositionSnap = new Vector3(1.5f, 0f, 0f);

            Assert.IsTrue(_manager.NudgePosition(handle, HandleAxes.X, 1f));
            Assert.That(target.position.x, Is.EqualTo(1.5f).Within(1e-4f));

            // Y has zero snap, so it falls back to the default step.
            Assert.IsTrue(_manager.NudgePosition(handle, HandleAxes.Y, 1f));
            Assert.That(target.position.y, Is.EqualTo(TransformHandleManager.DefaultPositionNudgeStep).Within(1e-4f));
        }

        [Test]
        public void NudgePosition_respects_Space_Self_vs_World()
        {
            var target = NewObject("target", Vector3.zero).transform;
            target.rotation = Quaternion.Euler(0f, 90f, 0f);
            var handle = _manager.CreateHandle(target);
            _manager.ChangeHandleSpace(handle, Space.Self);
            handle.PositionSnap = Vector3.one;

            // Local +X rotated +90 deg around Y points along world -Z.
            Assert.IsTrue(_manager.NudgePosition(handle, HandleAxes.X, 1f));
            Assert.That(target.position.x, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(target.position.z, Is.EqualTo(-1f).Within(1e-4f));

            _manager.ChangeHandleSpace(handle, Space.World);
            Assert.IsTrue(_manager.NudgePosition(handle, HandleAxes.X, 1f));
            Assert.That(target.position.x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(target.position.z, Is.EqualTo(-1f).Within(1e-4f));
        }

        [Test]
        public void NudgeRotation_uses_default_and_snap_and_respects_Space()
        {
            var target = NewObject("target", Vector3.zero).transform;
            var handle = _manager.CreateHandle(target);
            TransformHandleManager.ChangeHandleType(handle, HandleType.Rotation);
            _manager.ChangeHandleSpace(handle, Space.World);

            Assert.IsTrue(_manager.NudgeRotation(handle, HandleAxes.Y, 1f));
            Assert.That(Quaternion.Angle(target.rotation, Quaternion.Euler(0f, TransformHandleManager.DefaultRotationNudgeStep, 0f)),
                Is.LessThan(1e-3f));

            handle.RotationSnap = 45f;
            Assert.IsTrue(_manager.NudgeRotation(handle, HandleAxes.Y, 1f));
            Assert.That(Quaternion.Angle(target.rotation, Quaternion.Euler(0f, TransformHandleManager.DefaultRotationNudgeStep + 45f, 0f)),
                Is.LessThan(1e-3f));
        }

        [Test]
        public void NudgeScale_uses_default_and_ScaleSnap()
        {
            var target = NewObject("target", Vector3.zero).transform;
            var handle = _manager.CreateHandle(target);
            TransformHandleManager.ChangeHandleType(handle, HandleType.Scale);

            Assert.IsTrue(_manager.NudgeScale(handle, HandleAxes.Z, 1f));
            Assert.That(target.localScale.z, Is.EqualTo(1f + TransformHandleManager.DefaultScaleNudgeStep).Within(1e-4f));

            handle.ScaleSnap = new Vector3(0.5f, 0.5f, 0.5f);
            Assert.IsTrue(_manager.NudgeScale(handle, HandleAxes.X, -1f));
            Assert.That(target.localScale.x, Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void Nudge_respects_Axes_mask_and_zero_direction_without_firing_events()
        {
            var target = NewObject("target", Vector3.zero).transform;
            var handle = _manager.CreateHandle(target);
            handle.Axes = HandleAxes.X;

            var eventsFired = 0;
            handle.OnInteractionStartEvent += _ => eventsFired++;
            handle.OnInteractionEvent += _ => eventsFired++;
            handle.OnInteractionEndEvent += _ => eventsFired++;

            Assert.IsFalse(_manager.NudgePosition(handle, HandleAxes.Y, 1f));
            Assert.IsFalse(_manager.NudgePosition(handle, HandleAxes.X, 0f));
            Assert.AreEqual(0, eventsFired);
            Assert.AreEqual(Vector3.zero, target.position);
        }

        [Test]
        public void Nudge_updates_multi_target_group_and_emits_interaction_events_in_order()
        {
            var a = NewObject("a", new Vector3(0f, 0f, 0f)).transform;
            var b = NewObject("b", new Vector3(2f, 0f, 0f)).transform;
            var handle = _manager.CreateHandleFromList(new List<Transform> { a, b });
            _manager.ChangeHandleSpace(handle, Space.World);
            handle.PositionSnap = new Vector3(1f, 1f, 1f);

            var events = new List<string>();
            handle.OnInteractionStartEvent += _ => events.Add("start");
            handle.OnInteractionEvent += _ => events.Add("stay");
            handle.OnInteractionEndEvent += _ => events.Add("end");

            Assert.IsTrue(handle.Nudge(HandleAxes.X, 1f));

            Assert.That(a.position.x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(b.position.x, Is.EqualTo(3f).Within(1e-4f));
            CollectionAssert.AreEqual(new[] { "start", "stay", "end" }, events);
        }

        [Test]
        public void Nudge_dispatches_by_HandleType_via_Handle_wrapper()
        {
            var target = NewObject("target", Vector3.zero).transform;
            var handle = _manager.CreateHandle(target);
            _manager.ChangeHandleSpace(handle, Space.World);

            TransformHandleManager.ChangeHandleType(handle, HandleType.Position);
            Assert.IsTrue(handle.Nudge(HandleAxes.X, 1f));
            Assert.That(target.position.x, Is.EqualTo(TransformHandleManager.DefaultPositionNudgeStep).Within(1e-4f));

            TransformHandleManager.ChangeHandleType(handle, HandleType.Rotation);
            Assert.IsTrue(handle.Nudge(HandleAxes.Y, 1f));
            Assert.That(Quaternion.Angle(target.rotation, Quaternion.Euler(0f, TransformHandleManager.DefaultRotationNudgeStep, 0f)),
                Is.LessThan(1e-3f));

            TransformHandleManager.ChangeHandleType(handle, HandleType.Scale);
            Assert.IsTrue(handle.Nudge(HandleAxes.Z, 1f));
            Assert.That(target.localScale.z, Is.EqualTo(1f + TransformHandleManager.DefaultScaleNudgeStep).Within(1e-4f));
        }

        [Test]
        public void Nudge_validates_arguments()
        {
            var target = NewObject("target").transform;
            var handle = _manager.CreateHandle(target);

            Assert.Throws<ArgumentNullException>(() => _manager.Nudge(null, HandleAxes.X, 1f));
            Assert.Throws<ArgumentException>(() => _manager.NudgePosition(handle, HandleAxes.XY, 1f));

            var orphanGo = NewObject("orphan");
            orphanGo.SetActive(false);
            var orphan = orphanGo.AddComponent<Handle>();
            Assert.Throws<InvalidOperationException>(() => _manager.NudgePosition(orphan, HandleAxes.X, 1f));
        }
    }
}
