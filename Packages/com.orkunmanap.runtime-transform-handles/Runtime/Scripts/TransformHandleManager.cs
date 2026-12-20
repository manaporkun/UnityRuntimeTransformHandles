using System;
using System.Collections.Generic;
using TransformHandles.Utils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using static TransformHandles.Utils.InputWrapper;

namespace TransformHandles
{
    /// <summary>
    /// Central manager for all transform handles in the scene.
    /// Handles creation, destruction, and interaction with transform handles.
    /// </summary>
    public class TransformHandleManager : Singleton<TransformHandleManager>
    {
        private const int MaxRaycastHits = 16;
        private const float RaycastMaxDistance = 1000f;

        /// <summary>Default position step (in world units) used when a handle's <see cref="Handle.PositionSnap"/> is zero on the nudged axis.</summary>
        public const float DefaultPositionNudgeStep = 0.25f;

        /// <summary>Default rotation step (in degrees) used when a handle's <see cref="Handle.RotationSnap"/> is zero.</summary>
        public const float DefaultRotationNudgeStep = 15f;

        /// <summary>Default scale step used when a handle's <see cref="Handle.ScaleSnap"/> is zero on the nudged axis.</summary>
        public const float DefaultScaleNudgeStep = 0.1f;

        [SerializeField, FormerlySerializedAs("mainCamera")] private Camera _mainCamera;

        /// <summary>The main camera used for raycasting. Assign to recover when no <see cref="Camera.main"/> exists.</summary>
        public Camera MainCamera
        {
            get => _mainCamera;
            set => _mainCamera = value;
        }

        /// <inheritdoc cref="MainCamera"/>
        [Obsolete("Use MainCamera instead.")]
        public Camera mainCamera { get => MainCamera; set => MainCamera = value; }

        [Header("Prefabs")]
        [SerializeField] private GameObject transformHandlePrefab;
        [SerializeField] private GameObject ghostPrefab;

        [Header("Settings")]
        [Tooltip("Optional settings asset. If not assigned, uses the values below.")]
        [SerializeField] private TransformHandleSettings settings;
        [SerializeField] private LayerMask layerMask;
        [SerializeField] private string handleLayerName = "TransformHandle";
        [SerializeField] private Color highlightColor = Color.white;

        [Tooltip("Opt-in: when enabled, a handle interaction will not start while the pointer is " +
                 "over a uGUI element (requires an EventSystem in the scene). An interaction " +
                 "already in progress is never interrupted, even if the pointer moves over UI. " +
                 "Off by default so it never silently changes existing input behavior.")]
        [SerializeField] private bool blockWhenPointerOverUI;

        [Header("Shortcuts (used when no Settings asset is assigned)")]
        [SerializeField] private KeyCode positionShortcut = KeyCode.W;
        [SerializeField] private KeyCode rotationShortcut = KeyCode.E;
        [SerializeField] private KeyCode scaleShortcut = KeyCode.R;
        [SerializeField] private KeyCode allShortcut = KeyCode.A;
        [SerializeField] private KeyCode spaceShortcut = KeyCode.X;
        [SerializeField] private KeyCode pivotShortcut = KeyCode.Z;
        [SerializeField] private KeyCode nudgeNegativeXShortcut = KeyCode.LeftArrow;
        [SerializeField] private KeyCode nudgePositiveXShortcut = KeyCode.RightArrow;
        [SerializeField] private KeyCode nudgeNegativeYShortcut = KeyCode.DownArrow;
        [SerializeField] private KeyCode nudgePositiveYShortcut = KeyCode.UpArrow;
        [SerializeField] private KeyCode nudgeNegativeZShortcut = KeyCode.Comma;
        [SerializeField] private KeyCode nudgePositiveZShortcut = KeyCode.Period;

        /// <summary>
        /// Gets or sets the settings asset used by this manager.
        /// When set, the settings asset values override the serialized field values.
        /// </summary>
        public TransformHandleSettings Settings
        {
            get => settings;
            set => settings = value;
        }

        /// <summary>
        /// Opt-in. When true, a handle interaction will not start while the pointer is over a uGUI
        /// element (requires the uGUI package and an EventSystem in the scene). An in-progress
        /// interaction is never interrupted. Defaults to false so enabling the package never
        /// silently changes input behavior. Has no effect when uGUI is not installed.
        /// </summary>
        public bool BlockWhenPointerOverUI
        {
            get => blockWhenPointerOverUI;
            set => blockWhenPointerOverUI = value;
        }

        // Properties that check settings first, then fall back to serialized fields
        private bool ShortcutsEnabled => settings == null || settings.EnableShortcuts;
        private KeyCode PositionKey => settings != null ? settings.PositionKey : positionShortcut;
        private KeyCode RotationKey => settings != null ? settings.RotationKey : rotationShortcut;
        private KeyCode ScaleKey => settings != null ? settings.ScaleKey : scaleShortcut;
        private KeyCode AllKey => settings != null ? settings.AllKey : allShortcut;
        private KeyCode SpaceToggleKey => settings != null ? settings.SpaceToggleKey : spaceShortcut;
        private KeyCode PivotToggleKey => settings != null ? settings.PivotToggleKey : pivotShortcut;
        private KeyCode NudgeNegativeXKey => settings != null ? settings.NudgeNegativeXKey : nudgeNegativeXShortcut;
        private KeyCode NudgePositiveXKey => settings != null ? settings.NudgePositiveXKey : nudgePositiveXShortcut;
        private KeyCode NudgeNegativeYKey => settings != null ? settings.NudgeNegativeYKey : nudgeNegativeYShortcut;
        private KeyCode NudgePositiveYKey => settings != null ? settings.NudgePositiveYKey : nudgePositiveYShortcut;
        private KeyCode NudgeNegativeZKey => settings != null ? settings.NudgeNegativeZKey : nudgeNegativeZShortcut;
        private KeyCode NudgePositiveZKey => settings != null ? settings.NudgePositiveZKey : nudgePositiveZShortcut;
        private Color HighlightColorValue => settings != null ? settings.HighlightColor : highlightColor;

        private RaycastHit[] _rayHits;
        private static readonly RaycastHitDistanceComparer _rayHitComparer = new RaycastHitDistanceComparer();

        private Vector3 _previousMousePosition;
        private Vector3 _handleHitPoint;

        private HandleBase _previousAxis;
        private HandleBase _draggingHandle;
        private HandleBase _hoveredHandle;

        private Ghost _interactedGhost;
        private Handle _interactedHandle;

        private HashSet<Transform> _transformHashSet;
        private Dictionary<Handle, TransformGroup> _handleGroupMap;
        private Dictionary<Ghost, TransformGroup> _ghostGroupMap;

        private bool _handleActive;
        private bool _isInitialized;
        private int _handleLayer = -1;
        private bool _cameraMissingLogged;

        private void OnEnable()
        {
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            InitializeManager();
        }

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        }

        protected virtual void OnActiveSceneChanged(Scene arg0, Scene scene)
        {
            _isInitialized = false;
            InitializeManager();
        }

        private void InitializeManager()
        {
            if (_isInitialized) return;

            _mainCamera = _mainCamera == null ? Camera.main : _mainCamera;

            _handleGroupMap = new Dictionary<Handle, TransformGroup>();
            _ghostGroupMap = new Dictionary<Ghost, TransformGroup>();
            _transformHashSet = new HashSet<Transform>();

            InitializeHandleLayer();

            _rayHits = new RaycastHit[MaxRaycastHits];

            _isInitialized = true;
        }

        private void InitializeHandleLayer()
        {
            if (string.IsNullOrEmpty(handleLayerName))
            {
                _handleLayer = 0; // Default layer
                return;
            }

            _handleLayer = LayerMask.NameToLayer(handleLayerName);

            if (_handleLayer == -1)
            {
                Debug.LogWarning($"TransformHandles: Layer '{handleLayerName}' not found. Using default layer. " +
                                 $"Please add a layer named '{handleLayerName}' in Edit > Project Settings > Tags and Layers, " +
                                 $"or change the 'Handle Layer Name' in the TransformHandleManager.");
                _handleLayer = 0;
            }
            else
            {
                // Update the layerMask to include the handle layer
                layerMask |= (1 << _handleLayer);
            }
        }

        private void SetLayerRecursively(GameObject obj, int layer)
        {
            if (obj == null) return;

            obj.layer = layer;
            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        /// <summary>
        /// Creates a new handle for the specified target transform.
        /// </summary>
        /// <param name="target">The transform to create a handle for.</param>
        /// <returns>The created handle, or null if the target already has a handle.</returns>
        public Handle CreateHandle(Transform target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));

            if (_transformHashSet.Contains(target))
            {
                Debug.LogWarning($"TransformHandles: {target} already has a handle.");
                return null;
            }

            var ghost = CreateGhost();
            if (ghost == null)
            {
                Debug.LogError("Failed to create ghost");
                return null;
            }

            ghost.Initialize();

            var transformHandle = Instantiate(transformHandlePrefab).GetComponent<Handle>();
            SetLayerRecursively(transformHandle.gameObject, _handleLayer);
            transformHandle.Enable(ghost.transform);

            var group = new TransformGroup(ghost, transformHandle);

            _handleGroupMap.Add(transformHandle, group);
            _ghostGroupMap.Add(ghost, group);

            var success = AddTarget(target, transformHandle);
            if (!success)
            {
                // Tear down maps + ghost before destroying the GameObject so no orphan state leaks.
                RemoveHandle(transformHandle);
                DestroyHandle(transformHandle);
                return null;
            }

            _handleActive = true;

            return transformHandle;
        }

        /// <summary>
        /// Creates a handle for multiple transforms.
        /// </summary>
        /// <param name="targets">The list of transforms to create a handle for.</param>
        /// <returns>The created handle, or null if any target already has a handle.</returns>
        public Handle CreateHandleFromList(List<Transform> targets)
        {
            if (targets == null) throw new ArgumentNullException(nameof(targets));
            if (targets.Count == 0) throw new ArgumentException("Target list is empty.", nameof(targets));

            var ghost = CreateGhost();
            if (ghost == null)
            {
                Debug.LogError("Failed to create ghost");
                return null;
            }

            ghost.Initialize();

            var transformHandle = Instantiate(transformHandlePrefab).GetComponent<Handle>();
            SetLayerRecursively(transformHandle.gameObject, _handleLayer);
            transformHandle.Enable(ghost.transform);

            var group = new TransformGroup(ghost, transformHandle);
            _handleGroupMap.Add(transformHandle, group);
            _ghostGroupMap.Add(ghost, group);

            foreach (var target in targets)
            {
                if (_transformHashSet.Contains(target))
                {
                    Debug.LogWarning($"TransformHandles: {target} already has a handle.");
                    // Tear down maps + ghost (and roll back already-added targets) before
                    // destroying the GameObject so no orphan state leaks.
                    RemoveHandle(transformHandle);
                    DestroyHandle(transformHandle);
                    return null;
                }
                AddTarget(target, transformHandle);
            }

            _handleActive = true;

            return transformHandle;
        }

        private Ghost CreateGhost()
        {
            Ghost ghost;

            if (ghostPrefab == null)
            {
                var ghostObject = new GameObject("Ghost");
                ghost = ghostObject.AddComponent<Ghost>();
            }
            else
            {
                ghost = Instantiate(ghostPrefab).GetComponent<Ghost>();
            }

            return ghost;
        }

        /// <summary>
        /// Removes a handle from the manager.
        /// </summary>
        /// <param name="handle">The handle to remove.</param>
        public void RemoveHandle(Handle handle)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));

            if (_handleGroupMap == null) return;

            if (!_handleGroupMap.TryGetValue(handle, out var group))
            {
                // Already unmanaged: a create-path bail removes the handle, then DestroyImmediate
                // re-fires Handle.OnDestroy -> RemoveHandle. Idempotent no-op, not an error.
                return;
            }

            _handleGroupMap.Remove(handle);
            handle.Disable();

            foreach (var target in group.Transforms)
            {
                _transformHashSet.Remove(target);
            }

            var groupGhost = group.GroupGhost;
            if (groupGhost != null)
            {
                _ghostGroupMap.Remove(groupGhost);
                group.GroupGhost.Terminate();
            }

            if (_handleGroupMap.Count == 0) _handleActive = false;
        }

        private static void DestroyHandle(Handle handle)
        {
            DestroyImmediate(handle.gameObject);
        }

        /// <summary>
        /// Destroys all handles managed by this manager.
        /// </summary>
        public void DestroyAllHandles()
        {
            if (_handleGroupMap == null) return;

            // Snapshot the keys: DestroyHandle -> Handle.OnDestroy -> RemoveHandle mutates the
            // map, so iterating the live key collection throws InvalidOperationException.
            var handles = new List<Handle>(_handleGroupMap.Keys);
            foreach (var handle in handles)
            {
                DestroyHandle(handle);
            }

            _handleGroupMap.Clear();
            _ghostGroupMap.Clear();
            _transformHashSet.Clear();
            _handleActive = false;
        }

        /// <summary>
        /// Adds a target transform to an existing handle.
        /// </summary>
        /// <param name="target">The target transform to add.</param>
        /// <param name="handle">The handle to add the target to.</param>
        /// <returns>True if the target was added successfully.</returns>
        public bool AddTarget(Transform target, Handle handle)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));

            if (_transformHashSet.Contains(target))
            {
                Debug.LogWarning($"TransformHandles: {target} already has a handle.");
                return false;
            }

            if (!_handleGroupMap.TryGetValue(handle, out var group))
                throw new InvalidOperationException("Handle is not managed by this TransformHandleManager.");

            var targetAdded = group.AddTransform(target);
            if (!targetAdded)
            {
                Debug.LogWarning($"TransformHandles: {target} is relative to the selected ones.");
                return false;
            }

            var averagePosRotScale = group.GetAveragePosRotScale();
            group.GroupGhost.UpdateGhostTransform(averagePosRotScale);

            _transformHashSet.Add(target);

            return true;
        }

        /// <summary>
        /// Removes a target transform from a handle.
        /// </summary>
        /// <param name="target">The target transform to remove.</param>
        /// <param name="handle">The handle to remove the target from.</param>
        public void RemoveTarget(Transform target, Handle handle)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));

            if (!_transformHashSet.Contains(target))
            {
                Debug.LogWarning($"TransformHandles: {target} doesn't have a handle.");
                return;
            }

            _transformHashSet.Remove(target);

            if (!_handleGroupMap.TryGetValue(handle, out var group))
                throw new InvalidOperationException("Handle is not managed by this TransformHandleManager.");

            var groupElementsRemoved = group.RemoveTransform(target);
            if (groupElementsRemoved)
            {
                DestroyHandle(handle);
                return;
            }

            var averagePosRotScale = group.GetAveragePosRotScale();
            group.GroupGhost.UpdateGhostTransform(averagePosRotScale);
        }

        /// <summary>
        /// Returns the transforms manipulated by <paramref name="handle"/> — the actual selected
        /// objects, not the pivot. The result is a read-only, live view of the handle's current
        /// group (do not cache it across add/remove); empty if the handle is not managed here.
        /// </summary>
        /// <param name="handle">The handle to query.</param>
        public IReadOnlyCollection<Transform> GetTargets(Handle handle)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));
            if (_handleGroupMap != null && _handleGroupMap.TryGetValue(handle, out var group))
                return group.Transforms;
            return System.Array.Empty<Transform>();
        }

        protected virtual void Update()
        {
            if (!_handleActive) return;

            // Hover detection is unused while dragging (HandleOverEffect is gated off and a drag
            // can't start mid-hold), so skip the per-frame raycast + GetComponentInParent during a drag.
            if (_draggingHandle == null)
            {
                _hoveredHandle = null;
                _handleHitPoint = Vector3.zero;

                // Leaving the hovered handle null while the pointer is over UI both clears the
                // highlight and prevents MouseInput from starting a drag (it requires a hovered
                // handle). An interaction already in progress is unaffected — this branch only
                // runs when not dragging.
                if (!IsPointerOverUI())
                {
                    GetHandle(ref _hoveredHandle, ref _handleHitPoint);
                }

                HandleOverEffect(_hoveredHandle);
            }

            MouseInput();
            KeyboardInput();
        }

        /// <summary>
        /// Whether the pointer is currently over a uGUI element that should suppress starting a
        /// handle interaction. Returns false when <see cref="BlockWhenPointerOverUI"/> is disabled,
        /// no EventSystem is present, or the uGUI package is not installed. Override to plug in a
        /// different UI stack.
        /// </summary>
        protected virtual bool IsPointerOverUI()
        {
            if (!blockWhenPointerOverUI) return false;
#if TH_UGUI
            var eventSystem = UnityEngine.EventSystems.EventSystem.current;
            if (eventSystem == null) return false;

            // The no-arg overload only queries the mouse pointer. The package treats the first
            // active touch as the primary pointer (see InputWrapper), so on touch devices also
            // test that finger's pointer id — otherwise a tap over UI bypasses the guard.
            if (eventSystem.IsPointerOverGameObject()) return true;
            return HasActiveTouch && eventSystem.IsPointerOverGameObject(PrimaryTouchPointerId);
#else
            return false;
#endif
        }

        protected virtual void GetHandle(ref HandleBase handle, ref Vector3 hitPoint)
        {
            // Unity's overloaded == reports a destroyed camera as null, so this proactive check
            // covers the MissingReferenceException case the old per-frame try/catch handled.
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null)
                {
                    // No camera this frame (scene load, camera swap, etc.) is a recoverable
                    // transient. Skip raycasting and survive instead of self-destructing the
                    // DontDestroyOnLoad singleton. Assign 'MainCamera' to recover explicitly.
                    if (!_cameraMissingLogged)
                    {
                        Debug.LogWarning("TransformHandles: No main camera found; handle raycasting " +
                                         "is paused until a camera is available. Assign 'MainCamera' to recover.");
                        _cameraMissingLogged = true;
                    }
                    return;
                }
            }

            _cameraMissingLogged = false;

            var ray = _mainCamera.ScreenPointToRay(MousePosition);
            var size = Physics.RaycastNonAlloc(ray, _rayHits, RaycastMaxDistance, layerMask);

            if (size == 0)
            {
                return;
            }

            if (size > 1) Array.Sort(_rayHits, 0, size, _rayHitComparer);

            for (var i = 0; i < size; i++)
            {
                var hit = _rayHits[i];
                var hitCollider = hit.collider;
                if (hitCollider == null) continue;
                handle = hitCollider.gameObject.GetComponentInParent<HandleBase>();

                if (handle == null) continue;
                hitPoint = hit.point;
                return;
            }
        }

        protected virtual void HandleOverEffect(HandleBase handleBase)
        {
            if (_draggingHandle == null && _previousAxis != null && _previousAxis != handleBase)
            {
                _previousAxis.SetDefaultColor();
            }

            if (handleBase != null && _draggingHandle == null)
            {
                handleBase.SetColor(HighlightColorValue);
            }

            _previousAxis = handleBase;
        }

        protected virtual void MouseInput()
        {
            if (GetMouseButton(0) && _draggingHandle != null)
            {
                _draggingHandle.Interact(_previousMousePosition);
                OnInteraction();
            }

            if (GetMouseButtonDown(0) && _hoveredHandle != null)
            {
                _draggingHandle = _hoveredHandle;
                _draggingHandle.StartInteraction(_handleHitPoint);
                OnInteractionStart();
            }

            if (GetMouseButtonUp(0) && _draggingHandle != null)
            {
                _draggingHandle.EndInteraction();
                _draggingHandle = null;
                OnInteractionEnd();
            }

            _previousMousePosition = MousePosition;
        }

        protected virtual void KeyboardInput()
        {
            if (!ShortcutsEnabled) return;

            if (GetKeyDown(PositionKey))
            {
                foreach (var handle in _handleGroupMap.Keys)
                {
                    ChangeHandleType(handle, HandleType.Position);
                }
            }

            if (GetKeyDown(RotationKey))
            {
                foreach (var handle in _handleGroupMap.Keys)
                {
                    ChangeHandleType(handle, HandleType.Rotation);
                }
            }

            if (GetKeyDown(ScaleKey))
            {
                foreach (var handle in _handleGroupMap.Keys)
                {
                    ChangeHandleType(handle, HandleType.Scale);
                }
            }

            if (GetKeyDown(AllKey))
            {
                foreach (var handle in _handleGroupMap.Keys)
                {
                    ChangeHandleType(handle, HandleType.All);
                }
            }

            if (GetKeyDown(SpaceToggleKey))
            {
                foreach (var handle in _handleGroupMap.Keys)
                {
                    ChangeHandleSpace(handle, handle.Space == Space.World ? Space.Self : Space.World);
                }
            }

            if (GetKeyDown(PivotToggleKey))
            {
                foreach (var group in _handleGroupMap.Values)
                {
                    ChangeHandlePivot(group, !group.IsOriginOnCenter);
                }
            }

            // Ignore keyboard nudge shortcuts while a pointer drag is active to prevent conflicting transform state.
            if (_draggingHandle != null) return;

            if (GetKeyDown(NudgeNegativeXKey)) NudgeAllHandles(HandleAxes.X, -1f);
            if (GetKeyDown(NudgePositiveXKey)) NudgeAllHandles(HandleAxes.X, 1f);
            if (GetKeyDown(NudgeNegativeYKey)) NudgeAllHandles(HandleAxes.Y, -1f);
            if (GetKeyDown(NudgePositiveYKey)) NudgeAllHandles(HandleAxes.Y, 1f);
            if (GetKeyDown(NudgeNegativeZKey)) NudgeAllHandles(HandleAxes.Z, -1f);
            if (GetKeyDown(NudgePositiveZKey)) NudgeAllHandles(HandleAxes.Z, 1f);
        }

        private void NudgeAllHandles(HandleAxes axis, float direction)
        {
            if (_handleGroupMap == null || _handleGroupMap.Count == 0) return;

            var handles = new List<Handle>(_handleGroupMap.Keys);
            foreach (var handle in handles)
            {
                if (handle != null && _handleGroupMap.ContainsKey(handle))
                {
                    Nudge(handle, axis, direction);
                }
            }
        }

        protected virtual void OnInteractionStart()
        {
            _interactedHandle = _draggingHandle.ParentHandle;
            _interactedGhost = _handleGroupMap[_interactedHandle].GroupGhost;
            _interactedGhost.OnInteractionStart();

            _interactedHandle.InteractionStart();
        }

        protected virtual void OnInteraction()
        {
            _interactedGhost.OnInteraction(_interactedHandle.Type);
            _interactedHandle.InteractionStay();
        }

        protected virtual void OnInteractionEnd()
        {
            if (_interactedHandle == null) return;

            if (_handleGroupMap.TryGetValue(_interactedHandle, out var group))
            {
                group.UpdateBounds();
            }

            _interactedHandle.InteractionEnd();
        }

        /// <summary>
        /// Changes the type of a handle.
        /// </summary>
        /// <param name="handle">The handle to modify.</param>
        /// <param name="type">The new handle type.</param>
        public static void ChangeHandleType(Handle handle, HandleType type)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));
            handle.Type = type;
        }

        /// <summary>
        /// Changes the coordinate space of a handle.
        /// </summary>
        /// <param name="handle">The handle to modify.</param>
        /// <param name="space">The new coordinate space.</param>
        public void ChangeHandleSpace(Handle handle, Space space)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));
            handle.Space = space;

            var group = _handleGroupMap[handle];
            group.GroupGhost.UpdateGhostTransform(group.GetAveragePosRotScale());
        }

        /// <summary>
        /// Changes the pivot mode of a transform group.
        /// </summary>
        /// <param name="group">The transform group to modify.</param>
        /// <param name="originToCenter">Whether to set the origin to the center of bounds.</param>
        public void ChangeHandlePivot(TransformGroup group, bool originToCenter)
        {
            if (group == null) throw new ArgumentNullException(nameof(group));
            group.IsOriginOnCenter = originToCenter;
            group.GroupGhost.UpdateGhostTransform(group.GetAveragePosRotScale());
        }

        /// <summary>
        /// Nudges a managed handle by one step along a single axis according to its current <see cref="Handle.Type"/>.
        /// Uses <see cref="NudgePosition"/> for Position and combined Position modes, <see cref="NudgeRotation"/>
        /// for Rotation and RotationScale modes, and <see cref="NudgeScale"/> for Scale mode.
        /// </summary>
        /// <param name="handle">The managed handle to nudge.</param>
        /// <param name="axis">Single axis to nudge along (<see cref="HandleAxes.X"/>, <see cref="HandleAxes.Y"/>, or <see cref="HandleAxes.Z"/>).</param>
        /// <param name="direction">Direction and step multiplier (e.g. +1 or -1). Zero is a no-op.</param>
        /// <returns>True if the nudge was applied; false if skipped (disabled axis, zero direction, or active drag on this handle).</returns>
        public bool Nudge(Handle handle, HandleAxes axis, float direction = 1f)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));

            switch (handle.Type)
            {
                case HandleType.Position:
                case HandleType.PositionRotation:
                case HandleType.PositionScale:
                case HandleType.All:
                    return NudgePosition(handle, axis, direction);
                case HandleType.Rotation:
                case HandleType.RotationScale:
                    return NudgeRotation(handle, axis, direction);
                case HandleType.Scale:
                    return NudgeScale(handle, axis, direction);
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        /// <summary>
        /// Nudges a managed handle's position along a single axis by its <see cref="Handle.PositionSnap"/>
        /// increment (or <see cref="DefaultPositionNudgeStep"/> when snap is zero), respecting
        /// <see cref="Handle.Axes"/> and <see cref="Handle.Space"/>.
        /// </summary>
        /// <param name="handle">The managed handle to nudge.</param>
        /// <param name="axis">Single axis to nudge along (<see cref="HandleAxes.X"/>, <see cref="HandleAxes.Y"/>, or <see cref="HandleAxes.Z"/>).</param>
        /// <param name="direction">Direction and step multiplier (e.g. +1 or -1). Zero is a no-op.</param>
        /// <returns>True if the nudge was applied; false if skipped.</returns>
        public bool NudgePosition(Handle handle, HandleAxes axis, float direction = 1f)
        {
            if (!TryPrepareNudge(handle, axis, direction, out var group, out var axisVector))
                return false;

            var ghost = group.GroupGhost;
            var snap = Mathf.Abs(Vector3.Dot(handle.PositionSnap, axisVector));
            var step = snap > 0f ? snap : DefaultPositionNudgeStep;
            var delta = step * direction;

            var worldAxis = handle.Space == Space.Self
                ? ghost.transform.rotation * axisVector
                : axisVector;

            ghost.OnInteractionStart();
            handle.InteractionStart();

            var targetPosition = ghost.transform.position + worldAxis * delta;
            if (snap > 0f && handle.SnappingType == SnappingType.Absolute && handle.Space == Space.World)
            {
                if (axis == HandleAxes.X) targetPosition.x = SnapUtils.Snap(targetPosition.x, snap);
                else if (axis == HandleAxes.Y) targetPosition.y = SnapUtils.Snap(targetPosition.y, snap);
                else if (axis == HandleAxes.Z) targetPosition.z = SnapUtils.Snap(targetPosition.z, snap);
            }
            ghost.transform.position = targetPosition;

            ghost.OnInteraction(HandleType.Position);
            handle.InteractionStay();

            group.UpdateBounds();
            handle.InteractionEnd();
            return true;
        }

        /// <summary>
        /// Nudges a managed handle's rotation around a single axis by its <see cref="Handle.RotationSnap"/>
        /// increment (or <see cref="DefaultRotationNudgeStep"/> when snap is zero), respecting
        /// <see cref="Handle.Axes"/> and <see cref="Handle.Space"/>.
        /// </summary>
        /// <param name="handle">The managed handle to nudge.</param>
        /// <param name="axis">Single axis to rotate around (<see cref="HandleAxes.X"/>, <see cref="HandleAxes.Y"/>, or <see cref="HandleAxes.Z"/>).</param>
        /// <param name="direction">Direction and step multiplier (e.g. +1 or -1). Zero is a no-op.</param>
        /// <returns>True if the nudge was applied; false if skipped.</returns>
        public bool NudgeRotation(Handle handle, HandleAxes axis, float direction = 1f)
        {
            if (!TryPrepareNudge(handle, axis, direction, out var group, out var axisVector))
                return false;

            var ghost = group.GroupGhost;
            var snap = Mathf.Abs(handle.RotationSnap);
            var step = snap > 0f ? snap : DefaultRotationNudgeStep;
            var angleDegrees = step * direction;

            ghost.OnInteractionStart();
            handle.InteractionStart();

            if (handle.Space == Space.Self)
            {
                ghost.transform.localRotation = ghost.transform.localRotation * Quaternion.AngleAxis(angleDegrees, axisVector);
            }
            else
            {
                ghost.transform.rotation = Quaternion.AngleAxis(angleDegrees, axisVector) * ghost.transform.rotation;
            }

            ghost.OnInteraction(HandleType.Rotation);
            handle.InteractionStay();

            group.UpdateBounds();
            handle.InteractionEnd();
            return true;
        }

        /// <summary>
        /// Nudges a managed handle's scale along a single axis by its <see cref="Handle.ScaleSnap"/>
        /// increment (or <see cref="DefaultScaleNudgeStep"/> when snap is zero), respecting
        /// <see cref="Handle.Axes"/>.
        /// </summary>
        /// <param name="handle">The managed handle to nudge.</param>
        /// <param name="axis">Single axis to scale along (<see cref="HandleAxes.X"/>, <see cref="HandleAxes.Y"/>, or <see cref="HandleAxes.Z"/>).</param>
        /// <param name="direction">Direction and step multiplier (e.g. +1 or -1). Zero is a no-op.</param>
        /// <returns>True if the nudge was applied; false if skipped.</returns>
        public bool NudgeScale(Handle handle, HandleAxes axis, float direction = 1f)
        {
            if (!TryPrepareNudge(handle, axis, direction, out var group, out var axisVector))
                return false;

            var ghost = group.GroupGhost;
            var snap = Mathf.Abs(Vector3.Dot(handle.ScaleSnap, axisVector));
            var step = snap > 0f ? snap : DefaultScaleNudgeStep;
            var delta = step * direction;

            ghost.OnInteractionStart();
            handle.InteractionStart();

            ghost.transform.localScale += axisVector * delta;

            ghost.OnInteraction(HandleType.Scale);
            handle.InteractionStay();

            group.UpdateBounds();
            handle.InteractionEnd();
            return true;
        }

        private bool TryPrepareNudge(
            Handle handle,
            HandleAxes axis,
            float direction,
            out TransformGroup group,
            out Vector3 axisVector)
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));
            if (!TryGetSingleAxisVector(axis, out axisVector))
                throw new ArgumentException("Axis must be a single axis (HandleAxes.X, HandleAxes.Y, or HandleAxes.Z).", nameof(axis));

            if (_handleGroupMap == null || !_handleGroupMap.TryGetValue(handle, out group))
                throw new InvalidOperationException("Handle is not managed by this TransformHandleManager.");

            if (Mathf.Approximately(direction, 0f)) return false;
            if (!handle.Axes.HasAxis(axis)) return false;
            if (_draggingHandle != null && _interactedHandle == handle) return false;
            if (group.GroupGhost == null) return false;

            return true;
        }

        private static bool TryGetSingleAxisVector(HandleAxes axis, out Vector3 vector)
        {
            switch (axis)
            {
                case HandleAxes.X:
                    vector = Vector3.right;
                    return true;
                case HandleAxes.Y:
                    vector = Vector3.up;
                    return true;
                case HandleAxes.Z:
                    vector = Vector3.forward;
                    return true;
                default:
                    vector = Vector3.zero;
                    return false;
            }
        }

        /// <summary>
        /// Updates the position of all transforms in a group.
        /// </summary>
        public void UpdateGroupPosition(Ghost ghost, Vector3 positionChange)
        {
            if (_ghostGroupMap.TryGetValue(ghost, out var group))
            {
                group.UpdatePositions(positionChange);
            }
        }

        /// <summary>
        /// Updates the rotation of all transforms in a group.
        /// </summary>
        public void UpdateGroupRotation(Ghost ghost, Quaternion rotationChange)
        {
            if (_ghostGroupMap.TryGetValue(ghost, out var group))
            {
                group.UpdateRotations(rotationChange);
            }
        }

        /// <summary>
        /// Updates the scale of all transforms in a group.
        /// </summary>
        public void UpdateGroupScaleUpdate(Ghost ghost, Vector3 scaleChange)
        {
            if (_ghostGroupMap.TryGetValue(ghost, out var group))
            {
                group.UpdateScales(scaleChange);
            }
        }
    }

    internal class RaycastHitDistanceComparer : System.Collections.Generic.IComparer<RaycastHit>
    {
        public int Compare(RaycastHit x, RaycastHit y)
        {
            return x.distance.CompareTo(y.distance);
        }
    }
}
