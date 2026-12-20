using System;
using UnityEngine;

namespace TransformHandles
{
    /// <summary>
    /// Base class for all handle components (axes, planes, etc.).
    /// Provides common functionality for interaction, color management, and coordinate space transformations.
    /// </summary>
    public class HandleBase : MonoBehaviour
    {
        /// <summary>Event fired when interaction starts.</summary>
        public event Action InteractionStart;
        /// <summary>Event fired when interaction ends.</summary>
        public event Action InteractionEnd;
        /// <summary>Event fired during interaction with the current delta value.</summary>
        public event Action<float> InteractionUpdate;

        /// <summary>The parent handle that owns this component.</summary>
        public Handle ParentHandle { get; protected set; }

        /// <summary>
        /// Human-readable non-color label identifying this control (for example, "Position: X" or "Scale: Uniform").
        /// Populated during handle initialization and cached to avoid per-frame allocations.
        /// </summary>
        public string AxisLabel { get; private set; } = string.Empty;

        /// <summary>
        /// Semantic axis or plane role for this handle component.
        /// </summary>
        public HandleAxisRole AxisRole { get; private set; } = HandleAxisRole.None;

        /// <summary>Whether this handle component is currently showing its hover visual state.</summary>
        public bool IsHovered { get; private set; }

        /// <summary>The default color of this handle component.</summary>
        protected Color DefaultColor;

        /// <summary>Whether a runtime base color override has been applied via <see cref="SetBaseColor"/>.</summary>
        protected bool HasCustomBaseColor { get; private set; }

        /// <summary>The material used for rendering this component.</summary>
        protected Material Material;

        /// <summary>The point where the interaction started.</summary>
        protected Vector3 HitPoint;

        private bool _hasBaseLocalScale;
        private Vector3 _baseLocalScale;

        /// <summary>The change in value during interaction.</summary>
        public float Delta { get; set; }

        /// <inheritdoc cref="Delta"/>
        [Obsolete("Use Delta instead.")]
        public float delta { get => Delta; set => Delta = value; }

        /// <summary>
        /// The serialized initial default color configured on this component.
        /// Subclasses override this so <see cref="SetBaseColor"/> can preserve prefab alpha
        /// even before <c>Initialize</c> has run.
        /// </summary>
        protected virtual Color InitialDefaultColor => DefaultColor;

        protected virtual void OnDisable()
        {
            SetHoverVisual(false);
        }

        protected virtual void OnDestroy()
        {
            // Clear event subscribers to prevent memory leaks
            InteractionStart = null;
            InteractionEnd = null;
            InteractionUpdate = null;
        }

        /// <summary>
        /// Assigns cached axis metadata during handle initialization.
        /// </summary>
        /// <param name="axisLabel">Human-readable label for this control.</param>
        /// <param name="axisRole">Semantic axis or plane role.</param>
        internal void SetAxisMetadata(string axisLabel, HandleAxisRole axisRole)
        {
            AxisLabel = axisLabel ?? string.Empty;
            AxisRole = axisRole;
        }

        /// <summary>
        /// Synchronizes <see cref="DefaultColor"/> from the component's serialized default color
        /// unless a runtime base color has already been applied via <see cref="SetBaseColor"/>.
        /// </summary>
        /// <param name="serializedDefaultColor">The prefab/serialized default color.</param>
        protected void SyncDefaultColor(Color serializedDefaultColor)
        {
            if (!HasCustomBaseColor)
            {
                DefaultColor = serializedDefaultColor;
            }
        }

        /// <summary>
        /// Updates the base/default color of this handle component at runtime and persists it
        /// across subsequent <c>Initialize</c> rebuilds.
        /// </summary>
        /// <param name="color">The new base color.</param>
        /// <param name="preserveAlpha">When true, retains the component's existing alpha channel.</param>
        public virtual void SetBaseColor(Color color, bool preserveAlpha = true)
        {
            if (preserveAlpha)
            {
                color.a = HasCustomBaseColor ? DefaultColor.a : InitialDefaultColor.a;
            }

            DefaultColor = color;
            HasCustomBaseColor = true;

            if (!IsHovered)
            {
                SetDefaultColor();
            }
        }

        /// <summary>
        /// Applies or clears the non-color hover visual cue (scale emphasis) on this component,
        /// restoring the exact original local scale when hover ends or the component is disabled.
        /// </summary>
        /// <param name="isHovered">Whether the component is currently hovered.</param>
        /// <param name="hoverScaleMultiplier">Scale multiplier applied while hovered (default 1.1x).</param>
        public virtual void SetHoverVisual(bool isHovered, float hoverScaleMultiplier = 1.1f)
        {
            if (isHovered == IsHovered) return;

            if (isHovered)
            {
                _baseLocalScale = transform.localScale;
                _hasBaseLocalScale = true;
                IsHovered = true;
                transform.localScale = _baseLocalScale * hoverScaleMultiplier;
            }
            else
            {
                IsHovered = false;
                if (_hasBaseLocalScale)
                {
                    transform.localScale = _baseLocalScale;
                    _hasBaseLocalScale = false;
                }
            }
        }

        /// <summary>
        /// Resets the component to its default color.
        /// </summary>
        public virtual void SetDefaultColor()
        {
            if (Material != null && Material.color != DefaultColor)
                Material.color = DefaultColor;
        }

        /// <summary>
        /// Sets the component to the specified color.
        /// </summary>
        /// <param name="color">The color to apply.</param>
        public virtual void SetColor(Color color)
        {
            if (Material != null && Material.color != color)
                Material.color = color;
        }

        /// <summary>
        /// Called when interaction with this component begins.
        /// </summary>
        /// <param name="hitPoint">The world position where the interaction started.</param>
        public virtual void StartInteraction(Vector3 hitPoint)
        {
            HitPoint = hitPoint;
            InteractionStart?.Invoke();
        }

        /// <summary>
        /// Called during continuous interaction with this component.
        /// </summary>
        /// <param name="previousPosition">The previous mouse position.</param>
        public virtual void Interact(Vector3 previousPosition)
        {
            InteractionUpdate?.Invoke(Delta);
        }

        /// <summary>
        /// Called when interaction with this component ends.
        /// </summary>
        public virtual void EndInteraction()
        {
            InteractionEnd?.Invoke();
            Delta = 0;
            SetDefaultColor();
        }

        /// <summary>
        /// Gets an axis rotated according to the current coordinate space.
        /// </summary>
        /// <param name="axis">The axis in local space.</param>
        /// <returns>The axis rotated to match the current coordinate space.</returns>
        protected Vector3 GetRotatedAxis(Vector3 axis)
        {
            return ParentHandle.Space == Space.Self
                ? ParentHandle.Pivot.rotation * axis
                : axis;
        }

        /// <summary>
        /// Converts a HandleAxes enum value to a Vector3 direction.
        /// </summary>
        /// <param name="axes">The axes configuration.</param>
        /// <returns>A Vector3 with 1s for active axes and 0s for inactive ones.</returns>
        public static Vector3 GetVectorFromAxes(HandleAxes axes)
        {
            return axes switch
            {
                HandleAxes.X => new Vector3(1, 0, 0),
                HandleAxes.Y => new Vector3(0, 1, 0),
                HandleAxes.Z => new Vector3(0, 0, 1),
                HandleAxes.XY => new Vector3(1, 1, 0),
                HandleAxes.XZ => new Vector3(1, 0, 1),
                HandleAxes.YZ => new Vector3(0, 1, 1),
                _ => new Vector3(1, 1, 1)
            };
        }
    }
}
