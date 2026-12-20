using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TransformHandles.Tests
{
    public class HandleAppearanceAndHoverTests
    {
        private TransformHandleManager _manager;
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<Object> _assets = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            var cameraGo = NewObject("Main Camera", new Vector3(0f, 0f, -10f));
            var camera = cameraGo.AddComponent<Camera>();
            camera.tag = "MainCamera";

            _manager = TransformHandleManager.Instance;
            _manager.MainCamera = camera;
            _manager.Settings = null;
            _manager.DestroyAllHandles();
        }

        [TearDown]
        public void TearDown()
        {
            if (_manager != null)
            {
                _manager.Settings = null;
                _manager.DestroyAllHandles();
                Object.DestroyImmediate(_manager.gameObject);
                _manager = null;
            }

            foreach (var asset in _assets)
            {
                if (asset != null) Object.DestroyImmediate(asset);
            }
            _assets.Clear();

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

        private TransformHandleSettings CreateTrackedColorblindSettings()
        {
            var settings = TransformHandleSettings.CreateColorblindSafe();
            _assets.Add(settings);
            return settings;
        }

        private static void AssertRgbEqual(Color expected, Color actual, string message)
        {
            Assert.AreEqual(expected.r, actual.r, 0.01f, $"{message} (R)");
            Assert.AreEqual(expected.g, actual.g, 0.01f, $"{message} (G)");
            Assert.AreEqual(expected.b, actual.b, 0.01f, $"{message} (B)");
        }

        [Test]
        public void ApplySettings_updates_all_active_child_materials_and_preserves_translucent_alpha()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);
            handle.Type = HandleType.All;

            var posHandle = handle.GetComponentInChildren<PositionHandle>(true);
            var rotHandle = handle.GetComponentInChildren<RotationHandle>(true);
            var scaleHandle = handle.GetComponentInChildren<ScaleHandle>(true);

            var expectedPlaneAlpha = posHandle.XPlane.GetComponentInChildren<MeshRenderer>(true).material.color.a;
            var expectedGlobalAlpha = scaleHandle.GlobalScale.GetComponentInChildren<MeshRenderer>(true).material.color.a;

            var settings = CreateTrackedColorblindSettings();
            handle.ApplySettings(settings);

            AssertRgbEqual(settings.XAxisColor, posHandle.XAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Position X");
            AssertRgbEqual(settings.YAxisColor, posHandle.YAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Position Y");
            AssertRgbEqual(settings.ZAxisColor, posHandle.ZAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Position Z");

            var xzColor = posHandle.XPlane.GetComponentInChildren<MeshRenderer>(true).material.color;
            var xyColor = posHandle.YPlane.GetComponentInChildren<MeshRenderer>(true).material.color;
            var yzColor = posHandle.ZPlane.GetComponentInChildren<MeshRenderer>(true).material.color;
            AssertRgbEqual(settings.YAxisColor, xzColor, "Position XZ plane");
            AssertRgbEqual(settings.ZAxisColor, xyColor, "Position XY plane");
            AssertRgbEqual(settings.XAxisColor, yzColor, "Position YZ plane");
            Assert.AreEqual(expectedPlaneAlpha, xzColor.a, 0.01f, "Position plane alpha must be preserved");

            AssertRgbEqual(settings.XAxisColor, rotHandle.XAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Rotation X");
            AssertRgbEqual(settings.YAxisColor, rotHandle.YAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Rotation Y");
            AssertRgbEqual(settings.ZAxisColor, rotHandle.ZAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Rotation Z");

            AssertRgbEqual(settings.XAxisColor, scaleHandle.XAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Scale X");
            AssertRgbEqual(settings.YAxisColor, scaleHandle.YAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Scale Y");
            AssertRgbEqual(settings.ZAxisColor, scaleHandle.ZAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Scale Z");

            var globalColor = scaleHandle.GlobalScale.GetComponentInChildren<MeshRenderer>(true).material.color;
            AssertRgbEqual(settings.GlobalHandleColor, globalColor, "Scale Global");
            Assert.AreEqual(expectedGlobalAlpha, globalColor.a, 0.01f, "Scale Global alpha must be preserved");
        }

        [Test]
        public void ApplySettings_persists_across_type_and_axes_rebuilds()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);
            var settings = CreateTrackedColorblindSettings();
            handle.ApplySettings(settings);

            handle.Type = HandleType.Rotation;
            handle.Axes = HandleAxes.X;
            handle.Axes = HandleAxes.XYZ;

            var rotHandle = handle.GetComponentInChildren<RotationHandle>(true);
            AssertRgbEqual(settings.XAxisColor, rotHandle.XAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Rotation X after rebuild");
            AssertRgbEqual(settings.YAxisColor, rotHandle.YAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Rotation Y after rebuild");
            AssertRgbEqual(settings.ZAxisColor, rotHandle.ZAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Rotation Z after rebuild");

            handle.Type = HandleType.Scale;
            handle.Axes = HandleAxes.XY;
            handle.Axes = HandleAxes.XYZ;

            var scaleHandle = handle.GetComponentInChildren<ScaleHandle>(true);
            AssertRgbEqual(settings.XAxisColor, scaleHandle.XAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Scale X after rebuild");
            AssertRgbEqual(settings.GlobalHandleColor, scaleHandle.GlobalScale.GetComponentInChildren<MeshRenderer>(true).material.color, "Scale Global after rebuild");

            handle.Type = HandleType.Position;
            var posHandle = handle.GetComponentInChildren<PositionHandle>(true);
            AssertRgbEqual(settings.YAxisColor, posHandle.YAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "Position Y after rebuild");
        }

        [Test]
        public void Manager_auto_applies_settings_on_CreateHandle_and_CreateHandleFromList()
        {
            var settings = CreateTrackedColorblindSettings();
            _manager.Settings = settings;

            var singleHandle = _manager.CreateHandle(NewObject("single").transform);
            var singlePos = singleHandle.GetComponentInChildren<PositionHandle>(true);
            AssertRgbEqual(settings.XAxisColor, singlePos.XAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "CreateHandle X");
            AssertRgbEqual(settings.YAxisColor, singlePos.YAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "CreateHandle Y");

            var listHandle = _manager.CreateHandleFromList(new List<Transform>
            {
                NewObject("a").transform,
                NewObject("b", new Vector3(2f, 0f, 0f)).transform
            });
            var listPos = listHandle.GetComponentInChildren<PositionHandle>(true);
            AssertRgbEqual(settings.ZAxisColor, listPos.ZAxis.GetComponentInChildren<MeshRenderer>(true).material.color, "CreateHandleFromList Z");
        }

        [Test]
        public void AxisLabel_and_AxisRole_are_populated_for_all_13_handle_controls()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);
            handle.Type = HandleType.All;

            var pos = handle.GetComponentInChildren<PositionHandle>(true);
            var rot = handle.GetComponentInChildren<RotationHandle>(true);
            var scale = handle.GetComponentInChildren<ScaleHandle>(true);

            Assert.AreEqual("Position: X", pos.XAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.X, pos.XAxis.AxisRole);
            Assert.AreEqual("Position: Y", pos.YAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.Y, pos.YAxis.AxisRole);
            Assert.AreEqual("Position: Z", pos.ZAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.Z, pos.ZAxis.AxisRole);
            Assert.AreEqual("Position: XY Plane", pos.YPlane.AxisLabel);
            Assert.AreEqual(HandleAxisRole.XY, pos.YPlane.AxisRole);
            Assert.AreEqual("Position: XZ Plane", pos.XPlane.AxisLabel);
            Assert.AreEqual(HandleAxisRole.XZ, pos.XPlane.AxisRole);
            Assert.AreEqual("Position: YZ Plane", pos.ZPlane.AxisLabel);
            Assert.AreEqual(HandleAxisRole.YZ, pos.ZPlane.AxisRole);

            Assert.AreEqual("Rotation: X", rot.XAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.X, rot.XAxis.AxisRole);
            Assert.AreEqual("Rotation: Y", rot.YAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.Y, rot.YAxis.AxisRole);
            Assert.AreEqual("Rotation: Z", rot.ZAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.Z, rot.ZAxis.AxisRole);

            Assert.AreEqual("Scale: X", scale.XAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.X, scale.XAxis.AxisRole);
            Assert.AreEqual("Scale: Y", scale.YAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.Y, scale.YAxis.AxisRole);
            Assert.AreEqual("Scale: Z", scale.ZAxis.AxisLabel);
            Assert.AreEqual(HandleAxisRole.Z, scale.ZAxis.AxisRole);
            Assert.AreEqual("Scale: Uniform", scale.GlobalScale.AxisLabel);
            Assert.AreEqual(HandleAxisRole.Uniform, scale.GlobalScale.AxisRole);
        }

        [Test]
        public void Hover_updates_HoveredComponent_fires_event_and_restores_exact_local_scale()
        {
            var handle = _manager.CreateHandle(NewObject("target").transform);
            var pos = handle.GetComponentInChildren<PositionHandle>(true);
            var xAxis = pos.XAxis;
            var originalScale = xAxis.transform.localScale;

            var events = new List<HandleBase>();
            _manager.OnHoveredComponentChanged += c => events.Add(c);

            _manager.HandleOverEffect(xAxis);
            Assert.AreSame(xAxis, _manager.HoveredComponent);
            Assert.IsTrue(xAxis.IsHovered);
            Assert.AreEqual(originalScale * _manager.HoverScaleMultiplier, xAxis.transform.localScale);
            Assert.AreEqual(1, events.Count);
            Assert.AreSame(xAxis, events[0]);

            // Repeated hover on same axis must not stack scale or re-fire event.
            _manager.HandleOverEffect(xAxis);
            Assert.AreEqual(originalScale * _manager.HoverScaleMultiplier, xAxis.transform.localScale);
            Assert.AreEqual(1, events.Count);

            // Leaving hover restores exact original scale and fires null.
            _manager.HandleOverEffect(null);
            Assert.IsNull(_manager.HoveredComponent);
            Assert.IsFalse(xAxis.IsHovered);
            Assert.AreEqual(originalScale, xAxis.transform.localScale);
            Assert.AreEqual(2, events.Count);
            Assert.IsNull(events[1]);

            // Disabling the handle while hovered must also restore exact original scale.
            _manager.HandleOverEffect(xAxis);
            Assert.IsTrue(xAxis.IsHovered);
            handle.Disable();
            Assert.IsFalse(xAxis.IsHovered);
            Assert.AreEqual(originalScale, xAxis.transform.localScale);
        }
    }
}
