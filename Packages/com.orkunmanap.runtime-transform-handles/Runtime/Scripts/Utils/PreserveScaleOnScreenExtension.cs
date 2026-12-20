using UnityEngine;

namespace TransformHandles.Utils
{
    internal static class PreserveScaleOnScreenExtension
    {
        private static float _cachedFov = float.NaN;
        private static int _cachedScreenHeight = -1;
        private static float _cachedWorldUnitsPerPixel;

        public static void PreserveScaleOnScreen(this Transform transform, float currentFOV, float desiredSizeInPixels, Camera camera)
        {
            var position = transform.position;
            var cameraTransform = camera.transform;

            // Calculate the current distance to the camera near plane analytically.
            var currentDistanceToCamera = Mathf.Abs(
                Vector3.Dot(position - cameraTransform.position, cameraTransform.forward) - camera.nearClipPlane);

            var screenHeight = Screen.height;
            if (currentFOV != _cachedFov || screenHeight != _cachedScreenHeight)
            {
                _cachedFov = currentFOV;
                _cachedScreenHeight = screenHeight;
                _cachedWorldUnitsPerPixel = 2f * Mathf.Tan(currentFOV * 0.5f * Mathf.Deg2Rad) / screenHeight;
            }

            // Calculate the new scale based on the desired pixel size and the current distance and FOV.
            var desiredSizeInWorldUnits = _cachedWorldUnitsPerPixel * desiredSizeInPixels;
            var newScale = desiredSizeInWorldUnits * currentDistanceToCamera;
            var targetScale = new Vector3(newScale, newScale, newScale);

            // Set the new scale of the game object only when it changed.
            if (transform.localScale != targetScale)
            {
                transform.localScale = targetScale;
            }
        }
    }
}
