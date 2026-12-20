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
        public void CreateHandleFromList_parent_before_child_retains_only_parent_and_positions_pivot()
        {
            var parent = NewObject("parent", new Vector3(4f, 0f, 0f)).transform;
            var child = NewObject("child", new Vector3(100f, 0f, 0f)).transform;
            child.SetParent(parent);
            var sibling = NewObject("sibling", new Vector3(8f, 0f, 0f)).transform;

            var handle = _manager.CreateHandleFromList(new List<Transform> { parent, child, sibling });

            Assert.IsNotNull(handle);
            CollectionAssert.AreEquivalent(new[] { parent, sibling }, handle.Targets);
            Assert.AreEqual(new Vector3(6f, 0f, 0f), handle.Pivot.position);
        }

        [Test]
        public void CreateHandleFromList_child_before_parent_retains_only_parent_and_does_not_leak_child()
        {
            var parent = NewObject("parent", new Vector3(4f, 0f, 0f)).transform;
            var child = NewObject("child", new Vector3(100f, 0f, 0f)).transform;
            child.SetParent(parent);

            var handle = _manager.CreateHandleFromList(new List<Transform> { child, parent });

            Assert.IsNotNull(handle);
            CollectionAssert.AreEquivalent(new[] { parent }, handle.Targets);
            Assert.AreEqual(new Vector3(4f, 0f, 0f), handle.Pivot.position);

            // Superseded child must not remain leaked in the manager's transform set.
            var childHandle = _manager.CreateHandle(child);
            Assert.IsNotNull(childHandle);
        }

        [Test]
        public void CreateHandleFromList_rolls_back_on_duplicate_target_without_allocating_handle_or_ghost()
        {
            var a = NewObject("a").transform;
            var b = NewObject("b").transform;

            var ghostsBefore = _manager.GhostCreationCount;
            var handlesBefore = _manager.HandleCreationCount;

            var handle = _manager.CreateHandleFromList(new List<Transform> { a, b, a });

            Assert.IsNull(handle);
            Assert.AreEqual(ghostsBefore, _manager.GhostCreationCount, "No Ghost should be allocated on validation failure.");
            Assert.AreEqual(handlesBefore, _manager.HandleCreationCount, "No Handle should be allocated on validation failure.");
            Assert.IsNotNull(_manager.CreateHandle(a), "a must remain unmanaged after rollback.");
            Assert.IsNotNull(_manager.CreateHandle(b), "b must remain unmanaged after rollback.");
        }

        [Test]
        public void CreateHandleFromList_does_not_allocate_ghost_or_handle_when_target_already_managed()
        {
            var existing = NewObject("existing").transform;
            Assert.IsNotNull(_manager.CreateHandle(existing));

            var other = NewObject("other").transform;
            var ghostsBefore = _manager.GhostCreationCount;
            var handlesBefore = _manager.HandleCreationCount;

            Assert.IsNull(_manager.CreateHandleFromList(new List<Transform> { other, existing }));

            Assert.AreEqual(ghostsBefore, _manager.GhostCreationCount, "No Ghost should be allocated when a target is already managed.");
            Assert.AreEqual(handlesBefore, _manager.HandleCreationCount, "No Handle should be allocated when a target is already managed.");
            Assert.IsNotNull(_manager.CreateHandle(other), "other must remain unmanaged.");
        }

        [Test]
        public void CreateHandleFromList_handles_null_entries()
        {
            var a = NewObject("a", new Vector3(2f, 0f, 0f)).transform;
            var b = NewObject("b", new Vector3(6f, 0f, 0f)).transform;

            var handle = _manager.CreateHandleFromList(new List<Transform> { null, a, null, b });
            Assert.IsNotNull(handle);
            CollectionAssert.AreEquivalent(new[] { a, b }, handle.Targets);
            Assert.AreEqual(new Vector3(4f, 0f, 0f), handle.Pivot.position);

            var ghostsBefore = _manager.GhostCreationCount;
            var handlesBefore = _manager.HandleCreationCount;
            Assert.IsNull(_manager.CreateHandleFromList(new List<Transform> { null, null }));
            Assert.AreEqual(ghostsBefore, _manager.GhostCreationCount);
            Assert.AreEqual(handlesBefore, _manager.HandleCreationCount);
        }

        [Test]
        public void AddTargets_filters_parent_and_child_in_either_order_and_updates_pivot_once()
        {
            var root = NewObject("root", new Vector3(0f, 0f, 0f)).transform;
            var handle = _manager.CreateHandle(root);
            var group = _manager.GetGroup(handle);
            var ghost = group.GroupGhost;

            var parentA = NewObject("parentA", new Vector3(6f, 0f, 0f)).transform;
            var childA = NewObject("childA", new Vector3(50f, 0f, 0f)).transform;
            childA.SetParent(parentA);

            var parentB = NewObject("parentB", new Vector3(12f, 0f, 0f)).transform;
            var childB = NewObject("childB", new Vector3(60f, 0f, 0f)).transform;
            childB.SetParent(parentB);

            var updatesBefore = ghost.UpdateTransformCount;
            var centroidsBefore = group.CentroidCalculationCount;

            var added = _manager.AddTargets(new[] { parentA, childA, childB, parentB }, handle);

            Assert.AreEqual(2, added);
            CollectionAssert.AreEquivalent(new[] { root, parentA, parentB }, handle.Targets);
            Assert.AreEqual(new Vector3(6f, 0f, 0f), handle.Pivot.position);
            Assert.AreEqual(updatesBefore + 1, ghost.UpdateTransformCount, "AddTargets must update ghost transform once.");
            Assert.AreEqual(centroidsBefore + 1, group.CentroidCalculationCount, "AddTargets must compute centroid once.");
        }

        [Test]
        public void AddTargets_replaces_multiple_existing_children_and_syncs_manager_state()
        {
            var parent = NewObject("parent", new Vector3(10f, 0f, 0f)).transform;
            var childA = NewObject("childA", new Vector3(1f, 0f, 0f)).transform;
            var childB = NewObject("childB", new Vector3(3f, 0f, 0f)).transform;
            childA.SetParent(parent);
            childB.SetParent(parent);

            var handle = _manager.CreateHandleFromList(new List<Transform> { childA, childB });
            var added = _manager.AddTargets(new[] { parent }, handle);

            Assert.AreEqual(1, added);
            CollectionAssert.AreEquivalent(new[] { parent }, handle.Targets);
            Assert.AreEqual(new Vector3(10f, 0f, 0f), handle.Pivot.position);

            // Superseded children must be removed from _transformHashSet so they can be managed again.
            Assert.IsNotNull(_manager.CreateHandle(childA));
            Assert.IsNotNull(_manager.CreateHandle(childB));
        }

        [Test]
        public void AddTargets_handles_null_duplicate_and_already_managed_entries()
        {
            var existing = NewObject("existing").transform;
            _manager.CreateHandle(existing);

            var a = NewObject("a").transform;
            var b = NewObject("b", new Vector3(4f, 0f, 0f)).transform;
            var handle = _manager.CreateHandle(a);

            var added = _manager.AddTargets(new[] { null, existing, b, b, null }, handle);

            Assert.AreEqual(1, added);
            CollectionAssert.AreEquivalent(new[] { a, b }, handle.Targets);
            Assert.AreEqual(new Vector3(2f, 0f, 0f), handle.Pivot.position);
        }

        [Test]
        public void AddTarget_replacing_multiple_children_releases_superseded_children_from_manager()
        {
            var parent = NewObject("parent", new Vector3(5f, 0f, 0f)).transform;
            var childA = NewObject("childA").transform;
            var childB = NewObject("childB").transform;
            childA.SetParent(parent);
            childB.SetParent(parent);

            var handle = _manager.CreateHandleFromList(new List<Transform> { childA, childB });
            Assert.IsTrue(_manager.AddTarget(parent, handle));

            CollectionAssert.AreEquivalent(new[] { parent }, handle.Targets);
            Assert.IsNotNull(_manager.CreateHandle(childA));
            Assert.IsNotNull(_manager.CreateHandle(childB));
        }

        [Test]
        public void CreateHandleFromList_1000_targets_at_depth_5_uses_O_N_D_walks_and_single_pivot_update()
        {
            const int targetCount = 1000;
            const int depth = 5;
            var targets = new List<Transform>(targetCount);

            for (var i = 0; i < targetCount; i++)
            {
                Transform current = null;
                for (var d = 0; d <= depth; d++)
                {
                    var pos = d == depth ? new Vector3(i, 0f, 0f) : Vector3.zero;
                    var node = NewObject(d == depth ? $"target_{i}" : $"target_{i}_p{d}", pos).transform;
                    if (current != null) node.SetParent(current);
                    current = node;
                }
                targets.Add(current);
            }

            var handle = _manager.CreateHandleFromList(targets);

            Assert.IsNotNull(handle);
            Assert.AreEqual(targetCount, handle.Targets.Count);

            var group = _manager.GetGroup(handle);
            Assert.IsNotNull(group);
            Assert.LessOrEqual(group.LastParentWalkSteps, targetCount * depth,
                "CreateHandleFromList must execute at most N * D parent hops.");
            Assert.AreEqual(1, group.CentroidCalculationCount,
                "CreateHandleFromList must compute the centroid exactly once.");
            Assert.AreEqual(targetCount, group.LastCentroidMemberReads,
                "Centroid calculation must read each surviving target once.");
            Assert.AreEqual(1, group.GroupGhost.UpdateTransformCount,
                "CreateHandleFromList must call UpdateGhostTransform exactly once.");

            // Average of 0..999 is 499.5.
            Assert.That(Vector3.Distance(handle.Pivot.position, new Vector3(499.5f, 0f, 0f)), Is.LessThan(1e-2f));
        }
    }
}
