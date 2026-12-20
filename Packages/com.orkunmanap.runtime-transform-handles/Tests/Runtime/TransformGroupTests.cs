using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TransformHandles.Tests
{
    public class TransformGroupTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private Handle _handle;

        [SetUp]
        public void SetUp()
        {
            // Inactive so Handle.Awake/OnEnable (which would touch the manager singleton) stays dormant;
            // TransformGroup only reads the public `space` field, which defaults to Space.Self.
            var handleGo = NewObject("handle");
            handleGo.SetActive(false);
            _handle = handleGo.AddComponent<Handle>();
        }

        [TearDown]
        public void TearDown()
        {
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

        private TransformGroup NewGroup() => new TransformGroup(null, _handle);

        private Ghost NewGhost(Vector3 position)
        {
            // Ghost.Initialize touches the manager singleton, so it is deliberately NOT called;
            // UpdateRotations only reads GroupGhost.transform.position.
            var go = NewObject("ghost", position);
            return go.AddComponent<Ghost>();
        }

        private GameObject NewCube(string name, Vector3 position)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = position;
            _spawned.Add(go);
            return go;
        }

        [Test]
        public void AddTransform_accepts_unrelated_targets()
        {
            var group = NewGroup();
            Assert.IsTrue(group.AddTransform(NewObject("a").transform));
            Assert.IsTrue(group.AddTransform(NewObject("b").transform));
            Assert.AreEqual(2, group.Transforms.Count);
        }

        [Test]
        public void AddTransform_rejects_null()
        {
            var group = NewGroup();
            // AddTransform logs a warning on null; warnings do not fail the test.
            Assert.IsFalse(group.AddTransform(null));
            Assert.AreEqual(0, group.Transforms.Count);
        }

        [Test]
        public void AddTransform_rejects_child_of_existing_member()
        {
            var parent = NewObject("parent").transform;
            var child = NewObject("child").transform;
            child.SetParent(parent);

            var group = NewGroup();
            Assert.IsTrue(group.AddTransform(parent));
            Assert.IsFalse(group.AddTransform(child), "a child of an existing member is rejected");
            Assert.AreEqual(1, group.Transforms.Count);
            Assert.IsTrue(group.Transforms.Contains(parent));
        }

        [Test]
        public void AddTransform_adding_a_parent_replaces_its_existing_child()
        {
            var parent = NewObject("parent").transform;
            var child = NewObject("child").transform;
            child.SetParent(parent);

            var group = NewGroup();
            Assert.IsTrue(group.AddTransform(child));
            Assert.IsTrue(group.AddTransform(parent), "adding a parent removes the contained child and is accepted");
            Assert.AreEqual(1, group.Transforms.Count);
            Assert.IsTrue(group.Transforms.Contains(parent));
            Assert.IsFalse(group.Transforms.Contains(child));
        }

        [Test]
        public void GetAveragePosRotScale_averages_member_positions()
        {
            var group = NewGroup();
            group.AddTransform(NewObject("a", new Vector3(0f, 0f, 0f)).transform);
            group.AddTransform(NewObject("b", new Vector3(2f, 0f, 0f)).transform);
            group.AddTransform(NewObject("c", new Vector3(4f, 0f, 0f)).transform);

            var result = group.GetAveragePosRotScale();

            Assert.AreEqual(new Vector3(2f, 0f, 0f), result.Position);
            Assert.AreEqual(Vector3.one, result.Scale);
        }

        [Test]
        public void GetAveragePosRotScale_handles_empty_group()
        {
            var group = NewGroup();
            var result = group.GetAveragePosRotScale();

            Assert.AreEqual(Vector3.zero, result.Position);
            Assert.AreEqual(Quaternion.identity, result.Rotation);
            Assert.AreEqual(Vector3.one, result.Scale);
        }

        [Test]
        public void RemoveTransform_reports_when_group_becomes_empty()
        {
            var group = NewGroup();
            var a = NewObject("a").transform;
            var b = NewObject("b").transform;
            group.AddTransform(a);
            group.AddTransform(b);

            Assert.IsFalse(group.RemoveTransform(a), "still has one member");
            Assert.IsTrue(group.RemoveTransform(b), "now empty");
        }

        [Test]
        public void UpdateRotations_self_space_rotates_member_around_ghost()
        {
            _handle.Space = Space.Self;
            var ghost = NewGhost(Vector3.zero);
            var group = new TransformGroup(ghost, _handle);
            var target = NewObject("t", new Vector3(1f, 0f, 0f)).transform;
            group.AddTransform(target);

            // +90 deg about Y maps the +X axis to -Z.
            var delta = Quaternion.Euler(0f, 90f, 0f);
            group.UpdateRotations(delta);

            Assert.That(Vector3.Distance(target.position, new Vector3(0f, 0f, -1f)), Is.LessThan(1e-4f));
            Assert.That(Quaternion.Angle(target.rotation, delta), Is.LessThan(0.01f));
        }

        [Test]
        public void UpdateRotations_world_space_uses_true_axis_angle()
        {
            // Regression for the world-space path: a 120 deg rotation about (1,1,1) cyclically
            // permutes the axes (X->Y), so a member at (1,0,0) must land at (0,1,0). The old code
            // derived the axis/angle from rotationChange.eulerAngles and its magnitude, which is not
            // a valid axis/angle decomposition and lands the point somewhere else for this delta.
            _handle.Space = Space.World;
            var ghost = NewGhost(Vector3.zero);
            var group = new TransformGroup(ghost, _handle);
            var target = NewObject("t", new Vector3(1f, 0f, 0f)).transform;
            group.AddTransform(target);

            var delta = Quaternion.AngleAxis(120f, Vector3.one.normalized);
            group.UpdateRotations(delta);

            Assert.That(Vector3.Distance(target.position, new Vector3(0f, 1f, 0f)), Is.LessThan(1e-3f));
            Assert.That(Quaternion.Angle(target.rotation, delta), Is.LessThan(0.05f));
        }

        [Test]
        public void UpdateRotations_world_space_rotates_all_members_around_ghost()
        {
            _handle.Space = Space.World;
            var ghost = NewGhost(Vector3.zero);
            var group = new TransformGroup(ghost, _handle);
            var a = NewObject("a", new Vector3(1f, 0f, 0f)).transform;
            var b = NewObject("b", new Vector3(0f, 0f, 1f)).transform;
            group.AddTransform(a);
            group.AddTransform(b);

            // +90 deg about Y: (1,0,0)->(0,0,-1), (0,0,1)->(1,0,0).
            group.UpdateRotations(Quaternion.Euler(0f, 90f, 0f));

            Assert.That(Vector3.Distance(a.position, new Vector3(0f, 0f, -1f)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(b.position, new Vector3(1f, 0f, 0f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void UpdatePositions_offsets_all_members_by_the_delta()
        {
            var group = NewGroup();
            var a = NewObject("a", new Vector3(1f, 2f, 3f)).transform;
            var b = NewObject("b", new Vector3(-4f, 0f, 0f)).transform;
            group.AddTransform(a);
            group.AddTransform(b);

            group.UpdatePositions(new Vector3(0f, 5f, 0f));

            Assert.That(Vector3.Distance(a.position, new Vector3(1f, 7f, 3f)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(b.position, new Vector3(-4f, 5f, 0f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void UpdateScales_pivot_origin_adds_to_local_scale_and_keeps_position()
        {
            var group = NewGroup();
            group.IsOriginOnCenter = false;
            var t = NewObject("t", new Vector3(2f, 0f, 0f)).transform; // no renderer -> pivot path
            group.AddTransform(t);

            group.UpdateScales(new Vector3(0.5f, 0.5f, 0.5f));

            Assert.That(Vector3.Distance(t.localScale, new Vector3(1.5f, 1.5f, 1.5f)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(t.position, new Vector3(2f, 0f, 0f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void UpdateScales_center_origin_scales_centered_cube_without_moving_it()
        {
            // A primitive cube's mesh is centered on its transform, so center-origin scaling needs
            // no position compensation — exercises the IsOriginOnCenter + renderer branch and
            // confirms a centered object stays put while its scale grows.
            var group = NewGroup();
            group.IsOriginOnCenter = true;
            var cube = NewCube("cube", new Vector3(3f, 0f, 0f)).transform; // has MeshRenderer
            group.AddTransform(cube);

            group.UpdateScales(new Vector3(1f, 1f, 1f));

            Assert.That(Vector3.Distance(cube.localScale, new Vector3(2f, 2f, 2f)), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(cube.position, new Vector3(3f, 0f, 0f)), Is.LessThan(1e-3f));
        }

        [Test]
        public void AddTransforms_parent_before_child_retains_only_parent()
        {
            var grandparent = NewObject("grandparent", new Vector3(1f, 0f, 0f)).transform;
            var parent = NewObject("parent").transform;
            var child = NewObject("child").transform;
            parent.SetParent(grandparent);
            child.SetParent(parent);

            var group = NewGroup();
            var added = group.AddTransforms(new[] { grandparent, parent, child });

            Assert.AreEqual(1, added);
            Assert.AreEqual(1, group.Transforms.Count);
            Assert.IsTrue(group.Transforms.Contains(grandparent));
            Assert.IsFalse(group.Transforms.Contains(parent));
            Assert.IsFalse(group.Transforms.Contains(child));
        }

        [Test]
        public void AddTransforms_child_before_parent_retains_only_parent()
        {
            var grandparent = NewObject("grandparent", new Vector3(1f, 0f, 0f)).transform;
            var parent = NewObject("parent").transform;
            var child = NewObject("child").transform;
            parent.SetParent(grandparent);
            child.SetParent(parent);

            var group = NewGroup();
            var added = group.AddTransforms(new[] { child, parent, grandparent });

            Assert.AreEqual(1, added);
            Assert.AreEqual(1, group.Transforms.Count);
            Assert.IsTrue(group.Transforms.Contains(grandparent));
            Assert.IsFalse(group.Transforms.Contains(parent));
            Assert.IsFalse(group.Transforms.Contains(child));
        }

        [Test]
        public void AddTransforms_adding_parent_replaces_multiple_existing_children_and_syncs_maps()
        {
            var parent = NewObject("parent").transform;
            var childA = NewObject("childA").transform;
            var childB = NewObject("childB").transform;
            var unrelated = NewObject("unrelated").transform;
            childA.SetParent(parent);
            childB.SetParent(parent);

            var group = NewGroup();
            group.AddTransforms(new[] { childA, childB, unrelated });
            Assert.AreEqual(3, group.Transforms.Count);

            var added = group.AddTransforms(new[] { parent }, out var addedList, out var removedList);

            Assert.AreEqual(1, added);
            Assert.AreEqual(2, group.Transforms.Count);
            Assert.IsTrue(group.Transforms.Contains(parent));
            Assert.IsTrue(group.Transforms.Contains(unrelated));
            Assert.IsFalse(group.Transforms.Contains(childA));
            Assert.IsFalse(group.Transforms.Contains(childB));

            Assert.AreEqual(2, group.RenderersMap.Count);
            Assert.AreEqual(2, group.BoundsMap.Count);
            Assert.IsFalse(group.RenderersMap.ContainsKey(childA));
            Assert.IsFalse(group.RenderersMap.ContainsKey(childB));
            Assert.IsFalse(group.BoundsMap.ContainsKey(childA));
            Assert.IsFalse(group.BoundsMap.ContainsKey(childB));

            CollectionAssert.AreEquivalent(new[] { parent }, addedList);
            CollectionAssert.AreEquivalent(new[] { childA, childB }, removedList);
        }

        [Test]
        public void AddTransform_adding_parent_replaces_multiple_existing_children_and_syncs_maps()
        {
            var parent = NewObject("parent").transform;
            var childA = NewObject("childA").transform;
            var childB = NewObject("childB").transform;
            childA.SetParent(parent);
            childB.SetParent(parent);

            var group = NewGroup();
            Assert.IsTrue(group.AddTransform(childA));
            Assert.IsTrue(group.AddTransform(childB));
            Assert.IsTrue(group.AddTransform(parent, out var removed));

            Assert.AreEqual(1, group.Transforms.Count);
            Assert.IsTrue(group.Transforms.Contains(parent));
            Assert.AreEqual(1, group.RenderersMap.Count);
            Assert.AreEqual(1, group.BoundsMap.Count);
            CollectionAssert.AreEquivalent(new[] { childA, childB }, removed);
        }

        [Test]
        public void AddTransforms_skips_null_entries_and_deduplicates_candidates()
        {
            var a = NewObject("a").transform;
            var b = NewObject("b").transform;

            var group = NewGroup();
            var added = group.AddTransforms(new[] { null, a, a, null, b });

            Assert.AreEqual(2, added);
            Assert.AreEqual(2, group.Transforms.Count);
            Assert.IsTrue(group.Transforms.Contains(a));
            Assert.IsTrue(group.Transforms.Contains(b));
        }

        [Test]
        public void AddTransform_leaf_target_walks_only_its_own_ancestors_in_O_D()
        {
            const int depth = 5;
            var group = NewGroup();

            for (var i = 0; i < 50; i++)
            {
                var leaf = CreateChainAtDepth($"existing_{i}", depth);
                Assert.IsTrue(group.AddTransform(leaf));
                Assert.LessOrEqual(group.LastParentWalkSteps, depth,
                    "Adding a leaf transform must only walk its own parent chain (O(D)) and skip descendant scans.");
            }
        }

        [Test]
        public void AddTransforms_1000_unrelated_targets_at_depth_5_runs_in_O_N_D()
        {
            const int targetCount = 1000;
            const int depth = 5;
            var targets = new List<Transform>(targetCount);

            for (var i = 0; i < targetCount; i++)
            {
                targets.Add(CreateChainAtDepth($"leaf_{i}", depth));
            }

            var group = NewGroup();
            var added = group.AddTransforms(targets);

            Assert.AreEqual(targetCount, added);
            Assert.AreEqual(targetCount, group.Transforms.Count);
            Assert.LessOrEqual(group.LastParentWalkSteps, targetCount * depth,
                "Batch filtering must execute at most N * D parent hops.");
        }

        private Transform CreateChainAtDepth(string leafName, int depth)
        {
            Transform current = null;
            for (var d = 0; d <= depth; d++)
            {
                var node = NewObject(d == depth ? leafName : $"{leafName}_p{d}").transform;
                if (current != null) node.SetParent(current);
                current = node;
            }

            return current;
        }
    }
}
