using System;
using System.Collections.Generic;
using TransformHandles.Utils;
using UnityEngine;

namespace TransformHandles
{
    /// <summary>
    /// Manages a group of transforms that are controlled by a single handle.
    /// Handles position, rotation, and scale updates for all transforms in the group.
    /// </summary>
    public class TransformGroup
    {
        /// <summary>Gets the ghost (pivot point) associated with this group.</summary>
        public Ghost GroupGhost { get; }

        /// <summary>Gets the handle that controls this group.</summary>
        public Handle GroupHandle { get; }

        /// <summary>
        /// When true, transformations are centered on the combined bounds center.
        /// When false, transformations use the object pivots.
        /// </summary>
        public bool IsOriginOnCenter;

        /// <summary>Gets the set of transforms in this group.</summary>
        internal HashSet<Transform> Transforms { get; }

        /// <summary>
        /// The transforms in this group as a read-only, live view (the actual manipulated objects,
        /// not the pivot). Do not cache across add/remove.
        /// </summary>
        public IReadOnlyCollection<Transform> Targets => Transforms;

        /// <summary>Gets the mapping of transforms to their mesh renderers (if any).</summary>
        internal Dictionary<Transform, MeshRenderer> RenderersMap { get; }

        /// <summary>Gets the mapping of transforms to their cached bounds.</summary>
        internal Dictionary<Transform, Bounds> BoundsMap { get; }

        /// <summary>Number of parent-chain hops executed during the most recent add operation.</summary>
        internal int LastParentWalkSteps { get; private set; }

        /// <summary>Number of times <see cref="GetAveragePosRotScale"/> has been called on this group.</summary>
        internal int CentroidCalculationCount { get; private set; }

        /// <summary>Number of member transforms read during the most recent <see cref="GetAveragePosRotScale"/> call.</summary>
        internal int LastCentroidMemberReads { get; private set; }

        /// <summary>
        /// Creates a new transform group with the specified ghost and handle.
        /// </summary>
        /// <param name="groupGhost">The ghost (pivot point) for this group.</param>
        /// <param name="groupHandle">The handle that controls this group.</param>
        public TransformGroup(Ghost groupGhost, Handle groupHandle)
        {
            GroupGhost = groupGhost;
            GroupHandle = groupHandle;

            Transforms = new HashSet<Transform>();
            RenderersMap = new Dictionary<Transform, MeshRenderer>();
            BoundsMap = new Dictionary<Transform, Bounds>();
        }

        /// <summary>
        /// Adds a transform to the group if it's not null and not already relative to selected transforms.
        /// </summary>
        /// <param name="target">The transform to add.</param>
        /// <returns>True if the transform was added successfully, false if target is null or relative to existing transforms.</returns>
        public bool AddTransform(Transform target)
        {
            return AddTransform(target, out _);
        }

        /// <summary>
        /// Adds a transform to the group in O(D) ancestor-check time, skipping the descendant scan
        /// when <paramref name="target"/> has no children, and reports all superseded descendants removed.
        /// </summary>
        internal bool AddTransform(Transform target, out List<Transform> removedTransforms)
        {
            removedTransforms = null;
            LastParentWalkSteps = 0;

            if (target == null)
            {
                Debug.LogWarning("Cannot add null transform to group.");
                return false;
            }

            if (Transforms.Contains(target)) return false;

            var walkSteps = 0;
            for (var current = target.parent; current != null; current = current.parent)
            {
                walkSteps++;
                if (Transforms.Contains(current))
                {
                    LastParentWalkSteps = walkSteps;
                    return false;
                }
            }

            if (target.childCount > 0 && Transforms.Count > 0)
            {
                foreach (var existing in Transforms)
                {
                    for (var current = existing.parent; current != null; current = current.parent)
                    {
                        walkSteps++;
                        if (current == target)
                        {
                            if (removedTransforms == null) removedTransforms = new List<Transform>();
                            removedTransforms.Add(existing);
                            break;
                        }
                    }
                }

                if (removedTransforms != null)
                {
                    for (var i = 0; i < removedTransforms.Count; i++)
                    {
                        RemoveTransform(removedTransforms[i]);
                    }
                }
            }

            LastParentWalkSteps = walkSteps;
            InsertTransform(target);

            return true;
        }

        /// <summary>
        /// Adds a batch of transforms to the group, retaining only top-most ancestors in O(N * D) time
        /// and removing any existing members superseded by newly accepted ancestors in O(M * D) time.
        /// </summary>
        /// <param name="targets">The transforms to add.</param>
        /// <returns>The number of transforms added to the group.</returns>
        public int AddTransforms(IEnumerable<Transform> targets)
        {
            return AddTransforms(targets, out _, out _);
        }

        /// <summary>
        /// Adds a batch of transforms to the group and reports both accepted additions and any
        /// superseded existing descendants removed from the group.
        /// </summary>
        internal int AddTransforms(
            IEnumerable<Transform> targets,
            out List<Transform> addedTransforms,
            out List<Transform> removedTransforms)
        {
            if (targets == null) throw new ArgumentNullException(nameof(targets));

            var candidates = new HashSet<Transform>();
            foreach (var target in targets)
            {
                if (target == null)
                {
                    Debug.LogWarning("Cannot add null transform to group.");
                    continue;
                }

                if (!Transforms.Contains(target))
                {
                    candidates.Add(target);
                }
            }

            return AddValidatedCandidates(candidates, out addedTransforms, out removedTransforms);
        }

        /// <summary>
        /// Filters a pre-validated set of non-null candidate transforms against each other and existing
        /// group members, removes any superseded existing descendants, and inserts all surviving targets.
        /// </summary>
        internal int AddValidatedCandidates(
            HashSet<Transform> candidates,
            out List<Transform> addedTransforms,
            out List<Transform> removedTransforms)
        {
            addedTransforms = null;
            removedTransforms = null;
            LastParentWalkSteps = 0;

            if (candidates == null || candidates.Count == 0) return 0;

            var accepted = new HashSet<Transform>();
            var anyAcceptedHasChildren = false;
            var walkSteps = 0;

            foreach (var candidate in candidates)
            {
                if (candidate == null || Transforms.Contains(candidate)) continue;

                var hasSelectedAncestor = false;
                for (var current = candidate.parent; current != null; current = current.parent)
                {
                    walkSteps++;
                    if (candidates.Contains(current) || Transforms.Contains(current))
                    {
                        hasSelectedAncestor = true;
                        break;
                    }
                }

                if (!hasSelectedAncestor)
                {
                    accepted.Add(candidate);
                    if (candidate.childCount > 0) anyAcceptedHasChildren = true;
                }
            }

            if (accepted.Count == 0)
            {
                LastParentWalkSteps = walkSteps;
                return 0;
            }

            if (Transforms.Count > 0 && anyAcceptedHasChildren)
            {
                foreach (var existing in Transforms)
                {
                    for (var current = existing.parent; current != null; current = current.parent)
                    {
                        walkSteps++;
                        if (accepted.Contains(current))
                        {
                            if (removedTransforms == null) removedTransforms = new List<Transform>();
                            removedTransforms.Add(existing);
                            break;
                        }
                    }
                }

                if (removedTransforms != null)
                {
                    for (var i = 0; i < removedTransforms.Count; i++)
                    {
                        RemoveTransform(removedTransforms[i]);
                    }
                }
            }

            LastParentWalkSteps = walkSteps;

            addedTransforms = new List<Transform>(accepted.Count);
            foreach (var target in accepted)
            {
                InsertTransform(target);
                addedTransforms.Add(target);
            }

            return addedTransforms.Count;
        }

        private void InsertTransform(Transform target)
        {
            var meshRenderer = target.GetComponent<MeshRenderer>();

            Transforms.Add(target);
            RenderersMap.Add(target, meshRenderer);
            BoundsMap.Add(target, meshRenderer != null ? meshRenderer.bounds : target.GetBounds());
        }

        /// <summary>
        /// Removes a transform from the group.
        /// </summary>
        /// <param name="target">The transform to remove.</param>
        /// <returns>True if the group is now empty, false otherwise.</returns>
        public bool RemoveTransform(Transform target)
        {
            Transforms.Remove(target);
            RenderersMap.Remove(target);
            BoundsMap.Remove(target);

            return Transforms.Count == 0;
        }

        /// <summary>
        /// Updates the bounds for all transforms in the group.
        /// </summary>
        internal void UpdateBounds()
        {
            foreach (var (target, meshRenderer) in RenderersMap)
            {
                var bounds = meshRenderer ? meshRenderer.bounds : target.GetBounds();
                BoundsMap[target] = bounds;
            }
        }

        /// <summary>
        /// Updates the position of all transforms in the group.
        /// </summary>
        /// <param name="positionChange">The position change to apply.</param>
        internal void UpdatePositions(Vector3 positionChange)
        {
            foreach (var target in RenderersMap.Keys)
            {
                target.position += positionChange;
            }
        }

        /// <summary>
        /// Updates the rotation of all transforms in the group.
        /// </summary>
        /// <param name="rotationChange">The rotation change to apply.</param>
        internal void UpdateRotations(Quaternion rotationChange)
        {
            var ghostPosition = GroupGhost.transform.position;

            if (GroupHandle.Space == Space.Self)
            {
                foreach (var target in RenderersMap.Keys)
                {
                    target.position = rotationChange * (target.position - ghostPosition) + ghostPosition;
                    target.rotation = rotationChange * target.rotation;
                }
            }
            else
            {
                // Decompose the delta quaternion into a true axis + angle. The previous code used
                // rotationChange.eulerAngles as the axis and its magnitude as the angle, which is
                // not a valid axis/angle decomposition (it only happened to work for small
                // single-axis rotations and diverged for compound/off-axis or large deltas).
                rotationChange.ToAngleAxis(out var angleInDegrees, out var rotationAxis);

                // ToAngleAxis returns angle 0 (axis (1,0,0)) for the identity delta; skip the
                // no-op work and guard against any non-finite axis from float drift.
                if (Mathf.Approximately(angleInDegrees, 0f) || float.IsNaN(rotationAxis.x)) return;

                foreach (var target in RenderersMap.Keys)
                {
                    target.RotateAround(ghostPosition, rotationAxis, angleInDegrees);
                }
            }
        }

        /// <summary>
        /// Updates the scale of all transforms in the group.
        /// </summary>
        /// <param name="scaleChange">The scale change to apply.</param>
        internal void UpdateScales(Vector3 scaleChange)
        {
            foreach (var (target, meshRenderer) in RenderersMap)
            {
                if (IsOriginOnCenter && meshRenderer != null)
                {
                    var oldCenter = meshRenderer.bounds.center;
                    target.localScale += scaleChange;

                    // ReSharper disable once Unity.InefficientPropertyAccess
                    var newCenter = meshRenderer.bounds.center;
                    var change = newCenter - oldCenter;
                    target.position -= change;
                }
                else
                {
                    target.localScale += scaleChange;
                }
            }
        }

        /// <summary>
        /// Gets the center point of a transform based on the origin setting.
        /// </summary>
        private Vector3 GetCenterPoint(Transform target)
        {
            return IsOriginOnCenter ? BoundsMap[target].center : target.position;
        }

        /// <summary>
        /// Calculates the average position, rotation, and scale of all transforms in the group.
        /// </summary>
        /// <returns>The average position, rotation, and scale.</returns>
        public PosRotScale GetAveragePosRotScale()
        {
            CentroidCalculationCount++;

            var space = GroupHandle.Space;
            var averagePosRotScale = new PosRotScale();

            var transformsCount = Transforms.Count;
            LastCentroidMemberReads = transformsCount;
            if (transformsCount == 0)
            {
                averagePosRotScale.Position = Vector3.zero;
                averagePosRotScale.Rotation = Quaternion.identity;
                averagePosRotScale.Scale = Vector3.one;
                return averagePosRotScale;
            }

            var sumQuaternion = Quaternion.identity;
            var averagePosition = Vector3.zero;

            foreach (var target in Transforms)
            {
                averagePosition += GetCenterPoint(target);

                if (space == Space.World) continue;
                sumQuaternion *= target.rotation;
            }

            averagePosition /= transformsCount;

            averagePosRotScale.Position = averagePosition;
            averagePosRotScale.Rotation = sumQuaternion;
            averagePosRotScale.Scale = Vector3.one;

            return averagePosRotScale;
        }
    }
}
