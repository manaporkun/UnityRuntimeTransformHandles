using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace TransformHandles.Tests
{
    /// <summary>
    /// Verifies centralized material lifecycle behavior in <see cref="HandleBase"/> across
    /// all five concrete handle components and external subclasses: color transitions, default
    /// color resets, repeated initialization idempotency, owned material destruction on teardown,
    /// and preservation of externally assigned <see cref="HandleBase.Material"/>.
    /// </summary>
    public class HandleMaterialLifecycleTests
    {
        private sealed class ExternalMaterialHandle : HandleBase
        {
            public void Configure(Material externalMaterial, Color defaultColor)
            {
                Material = externalMaterial;
                DefaultColor = defaultColor;
            }
        }

        private TransformHandleManager _manager;
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<Material> _createdMaterials = new List<Material>();

        [SetUp]
        public void SetUp()
        {
            var cameraGo = NewObject("Main Camera", new Vector3(0f, 0f, -10f));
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

            foreach (var material in _createdMaterials)
            {
                if (material != null) Object.DestroyImmediate(material);
            }

            _createdMaterials.Clear();
        }

        private GameObject NewObject(string name, Vector3 position = default)
        {
            var go = new GameObject(name) { transform = { position = position } };
            _spawned.Add(go);
            return go;
        }

        private Handle CreateAllTypeHandle()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);
            handle.Type = HandleType.All;
            return handle;
        }

        private static List<HandleBase> GetAllHandleComponents(Handle handle)
        {
            var components = new List<HandleBase>();
            components.AddRange(handle.GetComponentsInChildren<PositionAxis>(true));
            components.AddRange(handle.GetComponentsInChildren<PositionPlane>(true));
            components.AddRange(handle.GetComponentsInChildren<RotationAxis>(true));
            components.AddRange(handle.GetComponentsInChildren<ScaleAxis>(true));
            components.AddRange(handle.GetComponentsInChildren<ScaleGlobal>(true));
            return components;
        }

        [Test]
        public void SetColor_and_SetDefaultColor_update_all_registered_renderers()
        {
            var handle = CreateAllTypeHandle();
            var components = GetAllHandleComponents(handle);

            Assert.IsNotEmpty(handle.GetComponentsInChildren<PositionAxis>(true));
            Assert.IsNotEmpty(handle.GetComponentsInChildren<PositionPlane>(true));
            Assert.IsNotEmpty(handle.GetComponentsInChildren<RotationAxis>(true));
            Assert.IsNotEmpty(handle.GetComponentsInChildren<ScaleAxis>(true));
            Assert.IsNotEmpty(handle.GetComponentsInChildren<ScaleGlobal>(true));

            var highlightColor = new Color(0.123f, 0.456f, 0.789f, 1f);

            foreach (var component in components)
            {
                var renderers = component.GetComponentsInChildren<MeshRenderer>(true);
                Assert.IsNotEmpty(renderers, $"{component.GetType().Name} must have at least one MeshRenderer");

                component.SetDefaultColor();
                var defaultColors = new Color[renderers.Length];
                for (var i = 0; i < renderers.Length; i++)
                {
                    Assert.IsNotNull(renderers[i].sharedMaterial);
                    defaultColors[i] = renderers[i].sharedMaterial.color;
                }

                component.SetColor(highlightColor);
                for (var i = 0; i < renderers.Length; i++)
                {
                    Assert.AreEqual(highlightColor, renderers[i].sharedMaterial.color,
                        $"{component.GetType().Name} renderer {i} must adopt highlight color");
                }

                component.SetDefaultColor();
                for (var i = 0; i < renderers.Length; i++)
                {
                    Assert.AreEqual(defaultColors[i], renderers[i].sharedMaterial.color,
                        $"{component.GetType().Name} renderer {i} must restore its default color");
                }
            }
        }

        [Test]
        public void Repeated_Initialize_via_Axes_change_reuses_existing_cloned_materials()
        {
            var handle = CreateAllTypeHandle();
            var components = GetAllHandleComponents(handle);

            var initialMaterials = new Dictionary<MeshRenderer, Material>();
            foreach (var component in components)
            {
                foreach (var renderer in component.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Assert.IsNotNull(renderer.sharedMaterial);
                    initialMaterials[renderer] = renderer.sharedMaterial;
                }
            }

            Assert.IsNotEmpty(initialMaterials);

            // Re-run Initialize on all five handle component types via repeated Axes changes.
            handle.Axes = HandleAxes.X;
            handle.Axes = HandleAxes.XYZ;
            handle.Axes = HandleAxes.XY;
            handle.Axes = HandleAxes.XYZ;

            foreach (var pair in initialMaterials)
            {
                Assert.AreSame(pair.Value, pair.Key.sharedMaterial,
                    $"Repeated Initialize on {pair.Key.name} must reuse the existing cloned material");
            }
        }

        [UnityTest]
        public IEnumerator Destroying_handle_destroys_owned_materials_and_preserves_shared_assets()
        {
            var handle = CreateAllTypeHandle();
            var components = GetAllHandleComponents(handle);

            var ownedMaterials = new List<Material>();
            foreach (var component in components)
            {
                foreach (var renderer in component.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Assert.IsNotNull(renderer.sharedMaterial);
                    ownedMaterials.Add(renderer.sharedMaterial);
                }
            }

            Assert.IsNotEmpty(ownedMaterials);

            // DestroyAllHandles calls DestroyImmediate on the handle GameObject, invoking HandleBase.OnDestroy.
            _manager.DestroyAllHandles();

            // Allow Unity's deferred Destroy(material) calls from OnDestroy to execute.
            yield return null;

            foreach (var material in ownedMaterials)
            {
                Assert.IsTrue(material == null,
                    "Every cloned material owned by HandleBase must be destroyed when the handle is destroyed");
            }

            // Creating a new handle must still succeed with intact shared material assets on the prefab.
            var nextHandle = CreateAllTypeHandle();
            foreach (var component in GetAllHandleComponents(nextHandle))
            {
                foreach (var renderer in component.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Assert.IsTrue(renderer.sharedMaterial != null,
                        "Prefab shared material assets must remain intact after destroying an earlier handle");
                }
            }
        }

        [UnityTest]
        public IEnumerator External_subclass_using_protected_Material_retains_color_and_is_not_destroyed()
        {
            var referenceHandle = CreateAllTypeHandle();
            var referenceRenderer = referenceHandle.GetComponentInChildren<MeshRenderer>(true);
            Assert.IsNotNull(referenceRenderer);
            Assert.IsNotNull(referenceRenderer.sharedMaterial);

            var externalMaterial = new Material(referenceRenderer.sharedMaterial);
            _createdMaterials.Add(externalMaterial);

            var defaultColor = Color.green;
            var highlightColor = Color.cyan;
            externalMaterial.color = defaultColor;

            var host = NewObject("ExternalHandle");
            var customHandle = host.AddComponent<ExternalMaterialHandle>();
            customHandle.Configure(externalMaterial, defaultColor);

            customHandle.SetColor(highlightColor);
            Assert.AreEqual(highlightColor, externalMaterial.color,
                "External subclasses assigning HandleBase.Material must continue updating color via SetColor");

            customHandle.SetDefaultColor();
            Assert.AreEqual(defaultColor, externalMaterial.color,
                "External subclasses assigning HandleBase.Material must continue restoring DefaultColor");

            Object.DestroyImmediate(host);
            yield return null;

            Assert.IsTrue(externalMaterial != null,
                "HandleBase.OnDestroy must not destroy an externally assigned Material");
        }
    }
}
