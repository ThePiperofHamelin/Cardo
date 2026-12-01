using System;
using Mirrorhold.E0;
using Mirrorhold.Planning;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Grid_System
{
    public class ObjectManipulator : MonoBehaviour, IPlanBuilding
    {
        // Config variables to adjust behaviour
        [SerializeField] private GameObject objectToManipulate;
        [SerializeField] private float rotationTime = 1.0f;
        [SerializeField] private float pickupAlpha = 0.8f;
        [SerializeField] private float pickupDistance = 1.0f;
        [SerializeField] private InputActionReference rotationAction;

        // Materials and shaders needed for visual feedback
        [SerializeField] private Material buildingMaterial;
        [SerializeField] private Material buildingTransparentMaterial;
        [SerializeField] private Material buildingSwapMaterial;
        [SerializeField] private Material swapPreviewMaterial;
        [SerializeField] private Material outlineShader;
        [SerializeField] private Material outlineWriter;

        [SerializeField] private FMODUnity.EventReference rotationEvent;
        [SerializeField] private FMODUnity.EventReference pickupEvent;
        [SerializeField] private FMODUnity.EventReference dropEvent;


        // Current state of object
        [HideInInspector] public bool objectSelected = false;
        [HideInInspector] public bool isPreview = false;
        private bool isPaused = false;

        // Expects FollowMouseOnGrid component
        private FollowMouseOnGrid _mouseFollowerComponent;
        private Renderer _renderer;

        // Keep an unwrapped target so rapid taps preserve both their count and their direction.
        private float _shownYaw, _targetYaw;
        private bool _gridTurnActive;
        private float _gridTurnStartYaw;
        private int _materialIndex;
        private Material _outlineShader;
        private Material _outlineWriter;
        private bool _pickedUp = false;
        private float _outlineThickness;
        private Vector3 _savedPosition;
        private Material _savedMaterial;
        private Transform _plot;
        private Transform Motion => _plot ? _plot : objectToManipulate.transform;
        public InputAction Rotation => rotationAction.action;
        private Material[] _ownedMaterials;
        private Material _liftMaterial;
        private PlacementRecordings _recordings;
        private AudioSource _audioSource;
        private GameObject _swappingObject;
        private GameObject _swapPreview;

        // Enable / disable outline shader
        private static readonly int OutlineEnabled = Shader.PropertyToID("_Enabled");

        public void AnimateQuarterTurn(int direction)
        {
            if (!_plot)
            {
                if (isPaused || isPreview || _gridTurnActive) return;
                _gridTurnStartYaw = _shownYaw;
                _gridTurnActive = true;
            }
            _targetYaw += direction * 90f;
            PlayPlacementSound(rotationEvent, _recordings.rotation);
        }

        public void OnPause(bool paused)
        {
            isPaused = paused;
            if (paused)
            {
                Revert();
            }
        }

        private void Revert()
        {
            if (_gridTurnActive) CancelGridTurn();
            if (_pickedUp)
            {
                var materials = _renderer.sharedMaterials;
                materials[_materialIndex] = buildingMaterial;
                _renderer.sharedMaterials = materials;

                Motion.position = _savedPosition;

                _pickedUp = false;
                _outlineShader.SetInteger(OutlineEnabled, 1);
                _outlineWriter.SetInteger(OutlineEnabled, 1);

                if (_swappingObject)
                {
                    Destroy(_swapPreview);
                    _swappingObject.GetComponent<Renderer>().material = _savedMaterial;
                    _swappingObject = null;
                }
            }
        }

        /// <summary>
        /// Pick up the object. Adjusts shaders and materials for visual feedback.
        /// </summary>
        /// <param name="newAlpha">The new transparency of the object while it is being picked up.</param>
        private void Pickup(float newAlpha)
        {
            if (isPaused || !objectSelected) return;

            // Increase alpha transparency
            if (!_liftMaterial) _liftMaterial = new Material(buildingTransparentMaterial);
            Color color = _liftMaterial.color;
            color.a = newAlpha;
            _liftMaterial.color = color;

            var materials = _renderer.sharedMaterials;
            materials[_materialIndex] = _liftMaterial;
            _renderer.sharedMaterials = materials;

            _pickedUp = true;
            _savedPosition = Motion.position;
            var position = Motion.position;
            position.y += pickupDistance;
            Motion.position = position;

            _outlineShader.SetInteger(OutlineEnabled, 0);
            _outlineWriter.SetInteger(OutlineEnabled, 0);
            PlayPlacementSound(pickupEvent, _recordings.pickup);
        }

        /// <summary>
        /// Drop the object. Places object on plane and reverts shaders from pickup.
        /// </summary>
        private void Drop()
        {
            if (isPaused || !objectSelected) return;
            // Revert alpha transparency
            var materials = _renderer.sharedMaterials;
            materials[_materialIndex] = buildingMaterial;
            _renderer.sharedMaterials = materials;

            var position = Motion.position;
            position.y = _savedPosition.y;
            Motion.position = position;

            _pickedUp = false;
            _outlineShader.SetInteger(OutlineEnabled, 1);
            _outlineWriter.SetInteger(OutlineEnabled, 1);

            if (_swappingObject)
            {
                Destroy(_swapPreview);
                _swappingObject.GetComponent<Renderer>().material = _savedMaterial;
                _swappingObject.transform.position = _savedPosition;
                _swappingObject = null;
            }
            PlayPlacementSound(dropEvent, _recordings.drop);
        }

        private void OnMouseDrag()
        {
            if (isPaused || _plot) return;
            if (!_pickedUp)
            {
                Pickup(pickupAlpha);
            }

            if (objectSelected)
            {
                _mouseFollowerComponent.FollowBuilding(_savedPosition);
            }
        }

        private void OnMouseUp()
        {
            if (_plot) return;
            Drop();
        }

        public void AttachToPlot(Transform plot, PlacementRecordings recordings)
        {
            _plot = plot;
            _recordings = recordings;
            ResetPose();
        }

        private void PlayPlacementSound(FMODUnity.EventReference cue, AudioClip recording)
        {
            try
            {
                if (!cue.IsNull && (!recording || FMODUnity.RuntimeManager.HasBankLoaded("Sound Effects")))
                {
                    FMODUnity.RuntimeManager.PlayOneShot(cue);
                    return;
                }
            }
            catch (Exception error) when (error.GetBaseException() is DllNotFoundException)
            {
                // The native library can be unavailable. Finish the move with the authored clip.
            }
            if (!recording) return;
            if (MusicManager.Instance)
            {
                MusicManager.Instance.PlayEffect(recording, .45f);
                return;
            }
            if (!_audioSource)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
            }
            _audioSource.PlayOneShot(recording, .45f);
        }

        public void ResetPose()
        {
            _shownYaw = _targetYaw = Motion.eulerAngles.y;
        }

        public void Lift() => Pickup(pickupAlpha);

        public void Release(bool accepted)
        {
            if (!_pickedUp) return;
            if (accepted) Drop();
            else Revert();
        }

        public void ShowExchangeTarget(bool active)
        {
            var materials = _renderer.sharedMaterials;
            materials[_materialIndex] = active ? buildingSwapMaterial : buildingMaterial;
            _renderer.sharedMaterials = materials;
        }

        public GameObject MakeExchangePreview(Transform parent)
        {
            // Preview only the parcel mesh, so its collider and input scripts cannot claim the destination.
            var preview = new GameObject("Swap preview", typeof(MeshFilter), typeof(MeshRenderer));
            preview.transform.SetParent(parent, false);
            preview.GetComponent<MeshFilter>().sharedMesh = GetComponent<MeshFilter>().sharedMesh;
            preview.GetComponent<MeshRenderer>().sharedMaterial = swapPreviewMaterial;
            preview.transform.localScale = transform.lossyScale;
            return preview;
        }

        private void Awake()
        {
            // Set component variables
            _renderer = objectToManipulate.GetComponent<Renderer>();
            _ownedMaterials = _renderer.materials;
            _materialIndex = Array.FindIndex(_ownedMaterials,
                mat => mat.shader.Equals(buildingMaterial.shader));

            _outlineShader = Array.Find(_ownedMaterials,
                mat => mat.shader.Equals(outlineShader.shader));
            _outlineWriter = Array.Find(_ownedMaterials,
                mat => mat.shader.Equals(outlineWriter.shader));
            if (!TryGetComponent(out _mouseFollowerComponent))
            {
                Debug.LogError(
                    "Failed to find FollowMouseOnGrid. Component required for ObjectManipulator to work.");
            }
        }


        private void CancelGridTurn()
        {
            _shownYaw = _targetYaw = _gridTurnStartYaw;
            Motion.rotation = Quaternion.Euler(0f, _shownYaw, 0f);
            _gridTurnActive = false;
        }

        // Keep the last pose eligible for rollback through its physics step.
        private void FixedUpdate()
        {
            if (!_gridTurnActive || isPaused) return;
            if (_shownYaw == _targetYaw)
                _gridTurnActive = false;
            else
                UpdateRotation(Time.fixedDeltaTime);
        }

        private void UpdateRotation(float deltaTime)
        {
            if (_shownYaw == _targetYaw) return;
            _shownYaw = rotationTime <= 0f ? _targetYaw :
                Mathf.MoveTowards(_shownYaw, _targetYaw, 90f * deltaTime / rotationTime);
            Motion.rotation = Quaternion.Euler(0f, _shownYaw, 0f);
            if (_swapPreview) _swapPreview.transform.rotation = Motion.rotation;
            if (_shownYaw == _targetYaw)
                _shownYaw = _targetYaw = Mathf.Repeat(_targetYaw, 360f);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_plot) return;
            var otherBuilding = other.GetComponentInParent<ObjectManipulator>();
            if (otherBuilding == this || (otherBuilding && otherBuilding.isPreview)) return;

            // Map-attached plots validate their proposed footprint before they animate.
            if (_gridTurnActive && !_pickedUp && !isPreview)
            {
                CancelGridTurn();
                return;
            }

            if (((_pickedUp && objectSelected) || isPreview) && otherBuilding &&
                !otherBuilding.objectSelected && otherBuilding.gameObject.CompareTag(objectToManipulate.tag))
            {

                _swappingObject = otherBuilding.gameObject;
                var targetRenderer = otherBuilding._renderer;
                _savedMaterial = targetRenderer.material;
                targetRenderer.material = buildingSwapMaterial;

                if (!isPreview)
                {
                    _swapPreview = Instantiate(_swappingObject);
                    _swapPreview.transform.position = _savedPosition;
                    _swapPreview.GetComponent<Renderer>().material = swapPreviewMaterial;
                    _swapPreview.GetComponent<ObjectManipulator>().isPreview = true;
                }
            }
        }

        // Remove object preview when not swapping
        private void OnTriggerExit(Collider other)
        {
            if (_plot) return;
            if (objectSelected && _swappingObject &&
                other.GetComponentInParent<ObjectManipulator>() == _swappingObject.GetComponent<ObjectManipulator>())
            {
                _swappingObject.GetComponent<Renderer>().material = _savedMaterial;
                _swappingObject = null;
                Destroy(_swapPreview);
            }
        }

        private void Start()
        {
            _outlineShader.SetInteger(OutlineEnabled, 0);
            _outlineWriter.SetInteger(OutlineEnabled, 0);
            _savedPosition = objectToManipulate.transform.position;
            if (!_plot) ResetPose();
        }

        // Update is called once per frame
        private void Update()
        {
            if (isPaused) return;

            if (objectSelected && !isPaused)
            {
                if (!_pickedUp)
                {
                    _outlineShader.SetInteger(OutlineEnabled, 1);
                    _outlineWriter.SetInteger(OutlineEnabled, 1);
                }
                else
                {
                    _outlineShader.SetInteger(OutlineEnabled, 0);
                    _outlineWriter.SetInteger(OutlineEnabled, 0);
                }

                if (!_plot)
                {
                    int turn = GridRotation.PressedTurn(Rotation);
                    if (turn != 0) AnimateQuarterTurn(turn);
                }
            }
            else
            {
                _outlineShader.SetInteger(OutlineEnabled, 0);
                _outlineWriter.SetInteger(OutlineEnabled, 0);
            }

            if (_plot) UpdateRotation(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (_ownedMaterials != null)
                foreach (var material in _ownedMaterials) Destroy(material);
            if (_liftMaterial) Destroy(_liftMaterial);
        }
    }
}
