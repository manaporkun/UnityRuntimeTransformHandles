using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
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
        public void InitializeHandleLayer_includes_default_layer_and_raycasts_hit_when_layer_is_missing()
        {
            _manager.LayerMaskValue = 0;
            _manager.HandleLayerName = "MissingTransformHandleLayer";

            LogAssert.Expect(LogType.Warning, new Regex("MissingTransformHandleLayer"));
            _manager.InitializeHandleLayer();

            Assert.AreEqual(0, _manager.HandleLayer);
            Assert.AreNotEqual(0, _manager.LayerMaskValue.value & (1 << 0),
                "Fallback to layer 0 must include layer 0 in layerMask so raycasts can hit handles.");

            var handle = _manager.CreateHandle(NewObject("target").transform);
            Assert.AreEqual(0, handle.gameObject.layer);
            AssertRaycastHitsHandle(handle, _manager.LayerMaskValue);
        }

        [Test]
        public void InitializeHandleLayer_includes_default_layer_and_raycasts_hit_when_layer_name_is_empty()
        {
            _manager.LayerMaskValue = 0;
            _manager.HandleLayerName = string.Empty;

            _manager.InitializeHandleLayer();

            Assert.AreEqual(0, _manager.HandleLayer);
            Assert.AreNotEqual(0, _manager.LayerMaskValue.value & (1 << 0),
                "Empty handleLayerName must include layer 0 in layerMask so raycasts can hit handles.");

            var handle = _manager.CreateHandle(NewObject("target").transform);
            Assert.AreEqual(0, handle.gameObject.layer);
            AssertRaycastHitsHandle(handle, _manager.LayerMaskValue);
        }

        [Test]
        public void InitializeHandleLayer_isolates_existing_layer_without_adding_default_layer()
        {
            var expectedLayer = LayerMask.NameToLayer("TransformHandle");
            Assert.AreNotEqual(-1, expectedLayer,
                "Test project must define the 'TransformHandle' layer to verify dedicated-layer isolation.");

            _manager.LayerMaskValue = 0;
            _manager.HandleLayerName = "TransformHandle";

            _manager.InitializeHandleLayer();

            Assert.AreEqual(expectedLayer, _manager.HandleLayer);
            Assert.AreNotEqual(0, _manager.LayerMaskValue.value & (1 << expectedLayer),
                "layerMask must include the configured TransformHandle layer.");
            Assert.AreEqual(0, _manager.LayerMaskValue.value & (1 << 0),
                "layerMask must not include layer 0 when a dedicated handle layer exists.");

            var handle = _manager.CreateHandle(NewObject("target").transform);
            Assert.AreEqual(expectedLayer, handle.gameObject.layer);
            AssertRaycastHitsHandle(handle, _manager.LayerMaskValue);
        }

        [Test]
        public void InitializeHandleLayer_preserves_existing_mask_bits_and_is_idempotent()
        {
            const int extraLayerBit = 1 << 4; // Water built-in layer
            _manager.LayerMaskValue = extraLayerBit;
            _manager.HandleLayerName = string.Empty;

            _manager.InitializeHandleLayer();
            var maskAfterFirst = _manager.LayerMaskValue.value;
            _manager.InitializeHandleLayer();

            Assert.AreEqual(extraLayerBit | (1 << 0), maskAfterFirst);
            Assert.AreEqual(maskAfterFirst, _manager.LayerMaskValue.value);
        }

        private static void AssertRaycastHitsHandle(Handle handle, LayerMask mask)
        {
            Physics.SyncTransforms();

            Collider targetCollider = null;
            foreach (var collider in handle.GetComponentsInChildren<Collider>(false))
            {
                if (!collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                if (collider.GetComponentInParent<HandleBase>() == null) continue;
                if (collider.bounds.size.sqrMagnitude <= 0f) continue;

                targetCollider = collider;
                break;
            }

            Assert.IsNotNull(targetCollider,
                "Created handle must expose at least one active collider on a HandleBase child.");

            var center = targetCollider.bounds.center;
            var offset = targetCollider.bounds.extents.magnitude + 5f;
            var ray = new Ray(center - Vector3.forward * offset, Vector3.forward);
            var hits = new RaycastHit[16];
            var hitCount = Physics.RaycastNonAlloc(ray, hits, offset * 2f, mask);

            Assert.Greater(hitCount, 0,
                "Physics.RaycastNonAlloc must hit the created handle collider using the initialized layerMask.");

            HandleBase hitHandleBase = null;
            for (var i = 0; i < hitCount; i++)
            {
                var candidate = hits[i].collider != null
                    ? hits[i].collider.gameObject.GetComponentInParent<HandleBase>()
                    : null;
                if (candidate != null && candidate.ParentHandle == handle)
                {
                    hitHandleBase = candidate;
                    break;
                }
            }

            Assert.IsNotNull(hitHandleBase,
                "Physics raycast must resolve to a HandleBase belonging to the created handle.");
        }
    }
}
