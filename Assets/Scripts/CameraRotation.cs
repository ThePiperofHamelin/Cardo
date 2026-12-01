using UnityEngine;
using UnityEngine.InputSystem;

public class CameraRotation : MonoBehaviour
{
    public InputActionReference look;
    public InputActionReference trackPointer;
    public float angleChangeRate = 40f;
    public bool invertVertRot = false;
    public bool invertHoriRot = false;
    public bool limitVertRot = true;
    public float degreesOfVertRot = 45f;

    //Note that the y axis is inverted by default
    private Vector2 directionMult = new Vector2(1, -1);
    private Vector3 currentEulerAngles;


    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (invertVertRot)
        {
            directionMult.y *= -1;
        }

        if (invertHoriRot)
        {
            directionMult.x *= -1;
        }

        currentEulerAngles = transform.eulerAngles;
    }

    Vector3 loopAngle()
    {
        currentEulerAngles.x = currentEulerAngles.x % 360;
        currentEulerAngles.y = currentEulerAngles.y % 360;
        currentEulerAngles.z = currentEulerAngles.z % 360;
        if (limitVertRot)
        {
            if (currentEulerAngles.x > -180 & currentEulerAngles.x < -degreesOfVertRot)
            {
                currentEulerAngles.x = -degreesOfVertRot;
            }
            else if (currentEulerAngles.x < 180 & currentEulerAngles.x > degreesOfVertRot)
            {
                currentEulerAngles.x = degreesOfVertRot;
            }
        }

        return currentEulerAngles;
    }

    void updateInversion(Vector2Int direction)
    {
        if (direction.x != directionMult.x)
        {
            directionMult.x = direction.x;
            invertHoriRot = !invertHoriRot;
        }
        else if (direction.y > 0 | direction.y < 0)
        {
            directionMult.y = -direction.y;
            if (direction.y > 0)
            {
                invertVertRot = false;
            }
            else
            {
                invertVertRot = true;
            }
        }
    }

    void updateAngle()
    {
        if (trackPointer.action.IsPressed())
        {
            Cursor.lockState = CursorLockMode.Locked;
            Vector2 pointerChangeVal =
                angleChangeRate * Time.deltaTime * directionMult * look.action.ReadValue<Vector2>();
            if (pointerChangeVal.magnitude != 0)
            {
                currentEulerAngles += new Vector3(pointerChangeVal.y, pointerChangeVal.x, 0);
                currentEulerAngles = loopAngle();
                transform.eulerAngles = currentEulerAngles;
            }
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
        }
    }

    // Update is called once per frame
    void Update()
    {
        updateAngle();
    }
}