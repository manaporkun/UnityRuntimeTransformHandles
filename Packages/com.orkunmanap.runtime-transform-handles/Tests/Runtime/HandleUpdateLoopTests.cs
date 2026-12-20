using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TransformHandles.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TransformHandles.Tests
{
    public class HandleUpdateLoopTests
    {
        private const float PlaneVisualOffset = 0.2f;

        private static readonly MethodInfo HandleLateUpdateMethod =
            typeof(Handle).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly MethodInfo PositionPlaneUpdateMethod =
            typeof(PositionPlane).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo QuadTransformField =
            typeof(PositionPlane).GetField("_quadTransform", BindingFlags.Instance | BindingFlags.NonPublic);

        private TransformHandleManager _manager;
        private Camera _camera;
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<Object> _spawnedAssets = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            var cameraGo = NewObject("Main Camera", new Vector3(0f, 0f, -10f));
            _camera = cameraGo.AddComponent<Camera>();
            _camera.tag = "MainCamera";
            _camera.fieldOfView = 60f;
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = 1000f;

            _manager = TransformHandleManager.Instance;
            _manager.MainCamera = _camera;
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

            foreach (var asset in _spawnedAssets)
            {
                if (asset != null) Object.DestroyImmediate(asset);
            }

            _spawnedAssets.Clear();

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

        private static void InvokeLateUpdate(Handle handle)
        {
            Assert.IsNotNull(HandleLateUpdateMethod, "Handle.LateUpdate must exist");
            HandleLateUpdateMethod.Invoke(handle, null);
        }

        private static void InvokeUpdate(PositionPlane plane)
        {
            Assert.IsNotNull(PositionPlaneUpdateMethod, "PositionPlane.Update must exist");
            PositionPlaneUpdateMethod.Invoke(plane, null);
        }

        private static Transform GetQuadTransform(PositionPlane plane)
        {
            Assert.IsNotNull(QuadTransformField, "PositionPlane._quadTransform must exist");
            var quadTransform = (Transform)QuadTransformField.GetValue(plane);
            Assert.IsNotNull(quadTransform, "PositionPlane quad transform must be initialized");
            return quadTransform;
        }

        private static Vector3 ComputeBaselinePlaneQuadLocalPosition(
            Handle handle,
            Camera camera,
            Vector3 axis1,
            Vector3 axis2)
        {
            var rAxis1 = handle.Space == Space.Self ? handle.Pivot.rotation * axis1 : axis1;
            var rAxis2 = handle.Space == Space.Self ? handle.Pivot.rotation * axis2 : axis2;

            var localAxis1 = Vector3.Angle(camera.transform.forward, rAxis1) < 90f ? -axis1 : axis1;
            var localAxis2 = Vector3.Angle(camera.transform.forward, rAxis2) < 90f ? -axis2 : axis2;
            return (localAxis1 + localAxis2) * PlaneVisualOffset;
        }

        private static void AssertVector3AreEqual(Vector3 expected, Vector3 actual, float tolerance, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, tolerance, message);
            Assert.AreEqual(expected.y, actual.y, tolerance, message);
            Assert.AreEqual(expected.z, actual.z, tolerance, message);
        }

        private static void AssertQuaternionAreEqual(Quaternion expected, Quaternion actual, float tolerance, string message = null)
        {
            Assert.Less(Quaternion.Angle(expected, actual), tolerance, message);
        }

        [Test]
        public void Idle_handle_and_position_planes_perform_zero_transform_writes()
        {
            var target = NewObject("target", new Vector3(1f, 2f, 3f)).transform;
            var handle = _manager.CreateHandle(target);
            handle.AutoScale = true;
            handle.Type = HandleType.Position;
            handle.Axes = HandleAxes.XYZ;

            var positionHandle = handle.GetComponentInChildren<PositionHandle>(true);
            Assert.IsNotNull(positionHandle);
            var planes = new[] { positionHandle.XPlane, positionHandle.YPlane, positionHandle.ZPlane };

            // First frame settles initial position, rotation, auto-scale, and plane quadrants.
            InvokeLateUpdate(handle);
            foreach (var plane in planes)
            {
                InvokeUpdate(plane);
            }

            handle.transform.hasChanged = false;
            foreach (var plane in planes)
            {
                GetQuadTransform(plane).hasChanged = false;
            }

            // Subsequent idle frames must not write to any Transform.
            for (var frame = 0; frame < 5; frame++)
            {
                InvokeLateUpdate(handle);
                foreach (var plane in planes)
                {
                    InvokeUpdate(plane);
                }
            }

            Assert.IsFalse(handle.transform.hasChanged, "Idle Handle.LateUpdate must not write to transform");
            foreach (var plane in planes)
            {
                Assert.IsFalse(
                    GetQuadTransform(plane).hasChanged,
                    $"Idle PositionPlane.Update must not write to {plane.name} quad transform");
            }
        }

        [Test]
        public void PreserveScaleOnScreen_analytic_math_matches_frustum_near_plane_across_camera_configs()
        {
            var testTransform = NewObject("scale_subject").transform;
            var frustumPlanes = new Plane[6];

            var cameraPositions = new[]
            {
                new Vector3(0f, 0f, -10f),
                new Vector3(5f, 3f, -7f),
                new Vector3(-4f, 8f, 12f)
            };
            var cameraRotations = new[]
            {
                Quaternion.identity,
                Quaternion.Euler(25f, -40f, 10f),
                Quaternion.Euler(-35f, 130f, -15f)
            };
            var fovs = new[] { 30f, 60f, 90f };
            var nearClips = new[] { 0.1f, 0.3f, 1.5f };
            var subjectPositions = new[]
            {
                Vector3.zero,
                new Vector3(2.5f, -1.25f, 4f),
                new Vector3(-6f, 4f, -2f)
            };
            const float desiredPixels = 192f;

            for (var i = 0; i < cameraPositions.Length; i++)
            {
                _camera.transform.position = cameraPositions[i];
                _camera.transform.rotation = cameraRotations[i];
                _camera.fieldOfView = fovs[i];
                _camera.nearClipPlane = nearClips[i];

                GeometryUtility.CalculateFrustumPlanes(_camera, frustumPlanes);

                foreach (var subjectPos in subjectPositions)
                {
                    testTransform.position = subjectPos;
                    testTransform.localScale = Vector3.one;

                    var baselineDistance = Mathf.Abs(frustumPlanes[4].GetDistanceToPoint(subjectPos));
                    var baselineScaleValue =
                        2f * Mathf.Tan(fovs[i] * 0.5f * Mathf.Deg2Rad) * desiredPixels / Screen.height * baselineDistance;
                    var expectedScale = new Vector3(baselineScaleValue, baselineScaleValue, baselineScaleValue);

                    testTransform.PreserveScaleOnScreen(fovs[i], desiredPixels, _camera);
                    AssertVector3AreEqual(
                        expectedScale,
                        testTransform.localScale,
                        1e-4f,
                        $"Analytic scale mismatch for camera config {i} and subject position {subjectPos}");

                    // Second call with identical inputs must not write localScale again.
                    testTransform.hasChanged = false;
                    testTransform.PreserveScaleOnScreen(fovs[i], desiredPixels, _camera);
                    Assert.IsFalse(testTransform.hasChanged, "Unchanged PreserveScaleOnScreen call must not write localScale");
                }
            }
        }

        [Test]
        public void PositionPlane_quad_positions_match_vector3_angle_across_all_eight_octants_in_world_and_self_space()
        {
            var target = NewObject("target").transform;
            var handle = _manager.CreateHandle(target);
            handle.Type = HandleType.Position;
            handle.Axes = HandleAxes.XYZ;

            var positionHandle = handle.GetComponentInChildren<PositionHandle>(true);
            Assert.IsNotNull(positionHandle);

            var planeConfigs = new[]
            {
                (plane: positionHandle.ZPlane, axis1: Vector3.forward, axis2: Vector3.up),
                (plane: positionHandle.XPlane, axis1: Vector3.right, axis2: Vector3.forward),
                (plane: positionHandle.YPlane, axis1: Vector3.right, axis2: Vector3.up)
            };

            var spaces = new[] { Space.World, Space.Self };
            var signs = new[] { -1f, 1f };

            foreach (var space in spaces)
            {
                handle.Space = space;
                handle.Pivot.rotation = space == Space.Self
                    ? Quaternion.Euler(35f, -50f, 20f)
                    : Quaternion.identity;
                InvokeLateUpdate(handle);

                foreach (var sx in signs)
                {
                    foreach (var sy in signs)
                    {
                        foreach (var sz in signs)
                        {
                            var forward = new Vector3(sx, sy, sz).normalized;
                            _camera.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

                            foreach (var (plane, axis1, axis2) in planeConfigs)
                            {
                                InvokeUpdate(plane);
                                var expected = ComputeBaselinePlaneQuadLocalPosition(handle, _camera, axis1, axis2);
                                AssertVector3AreEqual(
                                    expected,
                                    GetQuadTransform(plane).localPosition,
                                    1e-5f,
                                    $"Quad mismatch in {space} for octant ({sx},{sy},{sz}) on {plane.name}");
                            }
                        }
                    }
                }
            }

            // Rotating the pivot in Space.Self must immediately update the plane quadrant on the next Update.
            handle.Space = Space.Self;
            _camera.transform.rotation = Quaternion.LookRotation(new Vector3(1f, 1f, 1f).normalized, Vector3.up);
            handle.Pivot.rotation = Quaternion.identity;
            InvokeLateUpdate(handle);
            foreach (var (plane, axis1, axis2) in planeConfigs)
            {
                InvokeUpdate(plane);
                var expectedBefore = ComputeBaselinePlaneQuadLocalPosition(handle, _camera, axis1, axis2);
                AssertVector3AreEqual(expectedBefore, GetQuadTransform(plane).localPosition, 1e-5f);
            }

            handle.Pivot.rotation = Quaternion.Euler(0f, 180f, 0f);
            InvokeLateUpdate(handle);
            foreach (var (plane, axis1, axis2) in planeConfigs)
            {
                InvokeUpdate(plane);
                var expectedAfter = ComputeBaselinePlaneQuadLocalPosition(handle, _camera, axis1, axis2);
                AssertVector3AreEqual(expectedAfter, GetQuadTransform(plane).localPosition, 1e-5f);
            }
        }

        [Test]
        public void Runtime_config_changes_invalidate_caches_and_update_handle_on_next_frame()
        {
            var target = NewObject("target", new Vector3(0f, 0f, 2f)).transform;
            var handle = _manager.CreateHandle(target);
            handle.AutoScale = true;
            handle.AutoScaleSizeInPixels = 120f;
            handle.Type = HandleType.Position;
            handle.Axes = HandleAxes.XYZ;

            InvokeLateUpdate(handle);
            var baselineScale = handle.transform.localScale;
            Assert.Greater(baselineScale.x, 0f);

            // 1. Toggling AutoScale off allows manual scale, toggling back on re-syncs immediately.
            handle.AutoScale = false;
            handle.transform.localScale = new Vector3(5f, 5f, 5f);
            InvokeLateUpdate(handle);
            AssertVector3AreEqual(new Vector3(5f, 5f, 5f), handle.transform.localScale, 1e-5f);

            handle.AutoScale = true;
            InvokeLateUpdate(handle);
            AssertVector3AreEqual(baselineScale, handle.transform.localScale, 1e-4f);

            // 2. Changing AutoScaleSizeInPixels invalidates cache and updates scale on next frame.
            handle.AutoScaleSizeInPixels = 240f;
            InvokeLateUpdate(handle);
            var doubledScale = baselineScale * 2f;
            AssertVector3AreEqual(doubledScale, handle.transform.localScale, 1e-4f);

            // 3. Changing ScaleMultiplier while AutoScale is enabled invalidates cache and re-syncs.
            handle.ScaleMultiplier = 3f;
            AssertVector3AreEqual(new Vector3(3f, 3f, 3f), handle.transform.localScale, 1e-5f);
            InvokeLateUpdate(handle);
            AssertVector3AreEqual(doubledScale, handle.transform.localScale, 1e-4f);

            // 4. Calling ApplySettings while AutoScale is enabled invalidates cache and re-syncs.
            var settings = TransformHandleSettings.CreateDefault();
            _spawnedAssets.Add(settings);
            handle.ApplySettings(settings);
            AssertVector3AreEqual(Vector3.one * settings.HandleScale, handle.transform.localScale, 1e-5f);
            InvokeLateUpdate(handle);
            AssertVector3AreEqual(doubledScale, handle.transform.localScale, 1e-4f);

            // 5. Changing Space and Type updates handle rotation on next frame.
            var rotatedPivot = Quaternion.Euler(20f, 65f, 15f);
            handle.Pivot.rotation = rotatedPivot;
            handle.Space = Space.World;
            InvokeLateUpdate(handle);
            AssertQuaternionAreEqual(Quaternion.identity, handle.transform.rotation, 1e-3f);

            handle.Space = Space.Self;
            InvokeLateUpdate(handle);
            AssertQuaternionAreEqual(rotatedPivot, handle.transform.rotation, 1e-3f);

            handle.Space = Space.World;
            InvokeLateUpdate(handle);
            AssertQuaternionAreEqual(Quaternion.identity, handle.transform.rotation, 1e-3f);

            handle.Type = HandleType.Scale;
            InvokeLateUpdate(handle);
            AssertQuaternionAreEqual(rotatedPivot, handle.transform.rotation, 1e-3f);

            // 6. Changing Axes re-initializes planes and resets quadrant cache so Update re-orients quads.
            handle.Type = HandleType.Position;
            handle.Space = Space.World;
            _camera.transform.rotation = Quaternion.LookRotation(new Vector3(1f, 1f, 1f).normalized, Vector3.up);
            handle.Axes = HandleAxes.XY;
            handle.Axes = HandleAxes.XYZ;

            var positionHandle = handle.GetComponentInChildren<PositionHandle>(true);
            Assert.IsNotNull(positionHandle);
            InvokeUpdate(positionHandle.YPlane);
            var expectedYPlaneQuad = ComputeBaselinePlaneQuadLocalPosition(
                handle, _camera, Vector3.right, Vector3.up);
            AssertVector3AreEqual(
                expectedYPlaneQuad,
                GetQuadTransform(positionHandle.YPlane).localPosition,
                1e-5f);
        }
    }
}
