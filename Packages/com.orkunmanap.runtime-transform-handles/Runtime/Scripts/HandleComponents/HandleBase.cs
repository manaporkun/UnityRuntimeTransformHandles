using System;
using System.Collections.Generic;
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

        /// <summary>The default color of this handle component.</summary>
        protected Color DefaultColor;

        /// <summary>The material used for rendering this component.</summary>
        protected Material Material;

        /// <summary>The point where the interaction started.</summary>
        protected Vector3 HitPoint;

        private List<Material> _ownedMaterials;
        private List<MeshRenderer> _registeredRenderers;

        /// <summary>The change in value during interaction.</summary>
        public float Delta { get; set; }

        /// <inheritdoc cref="Delta"/>
        [Obsolete("Use Delta instead.")]
        public float delta { get => Delta; set => Delta = value; }

        protected virtual void OnDestroy()
        {
            // Destroy material instances cloned by RegisterMaterial; renderer.material clones
            // leak per handle create/destroy cycle otherwise. Externally assigned Material is untouched.
            if (_ownedMaterials != null)
            {
                for (var i = 0; i < _ownedMaterials.Count; i++)
                {
                    if (_ownedMaterials[i] != null)
                        Destroy(_ownedMaterials[i]);
                }

                _ownedMaterials.Clear();
            }

            _registeredRenderers?.Clear();

            // Clear event subscribers to prevent memory leaks
            InteractionStart = null;
            InteractionEnd = null;
            InteractionUpdate = null;
        }

        /// <summary>
        /// Clones and registers a renderer's material for color updates and teardown.
        /// Idempotent per renderer so repeated Initialize calls reuse the existing instance.
        /// </summary>
        /// <param name="renderer">The mesh renderer whose material should be managed.</param>
        protected void RegisterMaterial(MeshRenderer renderer)
        {
            if (renderer == null) return;

            if (_registeredRenderers == null)
            {
                _registeredRenderers = new List<MeshRenderer>(2);
                _ownedMaterials = new List<Material>(2);
            }
            else if (_registeredRenderers.Contains(renderer))
            {
                return;
            }

            _registeredRenderers.Add(renderer);
            var material = renderer.material;
            if (material != null)
                _ownedMaterials.Add(material);
        }

        /// <summary>
        /// Clones and registers two renderers' materials for color updates and teardown.
        /// Idempotent per renderer so repeated Initialize calls reuse existing instances.
        /// </summary>
        /// <param name="first">The first mesh renderer whose material should be managed.</param>
        /// <param name="second">The second mesh renderer whose material should be managed.</param>
        protected void RegisterMaterials(MeshRenderer first, MeshRenderer second)
        {
            RegisterMaterial(first);
            RegisterMaterial(second);
        }

        /// <summary>
        /// Resets the component to its default color.
        /// </summary>
        public virtual void SetDefaultColor()
        {
            ApplyColor(DefaultColor);
        }

        /// <summary>
        /// Sets the component to the specified color.
        /// </summary>
        /// <param name="color">The color to apply.</param>
        public virtual void SetColor(Color color)
        {
            ApplyColor(color);
        }

        private void ApplyColor(Color color)
        {
            if (_ownedMaterials != null && _ownedMaterials.Count > 0)
            {
                for (var i = 0; i < _ownedMaterials.Count; i++)
                {
                    var ownedMaterial = _ownedMaterials[i];
                    if (ownedMaterial != null && ownedMaterial.color != color)
                        ownedMaterial.color = color;
                }

                return;
            }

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
