using System;
using Grid_System;
using Mirrorhold.E0;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public class ObjectSelector : MonoBehaviour, IPlanSelector
{
    [FormerlySerializedAs("mouseAction")] [SerializeField]
    public InputActionReference mousePosition;

    public InputActionReference mouseClickAction;
    [SerializeField] private LayerMask layerMask;
    [SerializeField] private Camera sceneCamera;
    [SerializeField] public Grid grid;

    private GameObject _selectedObject;
    bool _mouseHeld = false;
    bool isPaused = false;
    bool districtRules;
    public InputAction Pointer => mousePosition.action;
    public InputAction Click => mouseClickAction.action;
    public bool Paused => isPaused;
    public void UseDistrictRules() => districtRules = true;

    private void DeselectObject()
    {
        if (_selectedObject)
        {
            ObjectManipulator component = _selectedObject.GetComponent<ObjectManipulator>();
            component.objectSelected = false;
        }
    }

    private void SelectObject(GameObject obj)
    {
        DeselectObject();

        _selectedObject = obj;
        ObjectManipulator component = _selectedObject.GetComponent<ObjectManipulator>();
        component.objectSelected = true;
    }

    private void SelectObjectUnderMouse()
    {
        Highlight(PickAt(Pointer.ReadValue<Vector2>()));
    }

    public GameObject PickAt(Vector2 screenPoint)
    {
        if (!sceneCamera.pixelRect.Contains(screenPoint)) return null;
        Ray ray = sceneCamera.ScreenPointToRay(screenPoint);
        if (Physics.Raycast(ray, out var hit, sceneCamera.farClipPlane, layerMask, QueryTriggerInteraction.Collide)
            && hit.collider.TryGetComponent<ObjectManipulator>(out var building))
            return building.gameObject;
        return null;
    }

    public void Highlight(GameObject building)
    {
        if (_selectedObject == building) return;
        if (building) SelectObject(building);
        else
        {
            DeselectObject();
            _selectedObject = null;
        }
    }

    public void OnPause(bool paused)
    {
        isPaused = paused;
        if (_selectedObject)
        {
            ObjectManipulator component = _selectedObject.GetComponent<ObjectManipulator>();
            component.OnPause(paused);
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (isPaused || districtRules) return;
        if (mouseClickAction.action.IsPressed() && mousePosition.action.triggered)
        {
            if (!_mouseHeld)
            {
                SelectObjectUnderMouse();
                _mouseHeld = true;
            }
        }
        else if (mouseClickAction.action.WasReleasedThisFrame())
        {
            if (_mouseHeld)
            {
                _mouseHeld = false;
            }
            else
            {
                SelectObjectUnderMouse();
            }
        }
    }
}
