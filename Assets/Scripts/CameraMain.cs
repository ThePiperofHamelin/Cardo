using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class CameraMain : MonoBehaviour, Mirrorhold.E0.IPlanCamera
{
    public InputActionReference look;
    public InputActionReference trackPointer;
    public float angleChangeRate = 40f;
    public bool invertVertRot = true;
    public bool invertHoriRot;
    public bool limitVertRot;
    public bool limitHoriRot;
    //ONLY USE FREECAM WITH A NON ORTHOGRAPHIC CAMERA (Just in case, it turns on the right setting for different modes)
    public bool freeCam;
    public bool panning;
    public float degreesOfVertRot;
    public float degreesOfHoriRot;
    public List<Vector3> newPositions;
    public Transform rotationCenter;
    public float switchCooldown;
    private int curPos;
    private float curTime;
    private bool isZero;

    public InputActionReference movement;
    public float baseSpeed = 10f;
    

    
    private Vector2 directionMult = new Vector2(1,1);
    private Vector3 currentEulerAngles = Vector3.zero;
    private Vector3 origAngles;

    public void SetPlanInputEnabled(bool active) => enabled = active;

    public void CenterPlan(Vector3 focus, bool reset)
    {
        Vector3 offset = newPositions[0] - rotationCenter.position;
        var delta = focus - rotationCenter.position;
        rotationCenter.position = focus;
        newPositions[0] = focus + offset;
        transform.position = reset ? newPositions[0] : transform.position + delta;
        if (reset) lookAtObject(rotationCenter);
        movement.action.Enable();
    }
    
    
    
    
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
        Camera cam = GetComponent<Camera>();
        if (!freeCam)
        {
            //Camera cam = GetComponent<Camera>();
            cam.orthographic = true;
            transform.position = newPositions[0];
            this.lookAtObject(rotationCenter);
        }
        else
        {
            cam.orthographic = false;
        }

        origAngles = transform.eulerAngles;
    }

    Vector3 loopAngle()
    {
        currentEulerAngles.x = currentEulerAngles.x%360;
        currentEulerAngles.y = currentEulerAngles.y%360;
        currentEulerAngles.z = currentEulerAngles.z%360;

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
        else if (limitHoriRot)
        {
            if (currentEulerAngles.y > -180 & currentEulerAngles.y < -degreesOfHoriRot)
                {
                    currentEulerAngles.y = -degreesOfHoriRot;
                }
            else if (currentEulerAngles.y < 180 & currentEulerAngles.y > degreesOfHoriRot)
            {
                currentEulerAngles.y = degreesOfHoriRot;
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

    void updateAngle(bool updateLook)
    {
        if (freeCam)
        {
            
            if (trackPointer.action.IsPressed())
            {
                Vector2 pointerChangeVal = angleChangeRate * Time.deltaTime * directionMult * look.action.ReadValue<Vector2>();
                if (pointerChangeVal.magnitude != 0)
                {
                    currentEulerAngles += new Vector3(pointerChangeVal.y,pointerChangeVal.x,0);
                    currentEulerAngles = loopAngle();
                    transform.eulerAngles = currentEulerAngles + origAngles;
                }
            }
        }
        else if(updateLook)
        {
            lookAtObject(rotationCenter);
        }
    }


    bool movementController()
    {
        Vector2 moveDirection = movement.action.ReadValue<Vector2>();
        if (freeCam || panning)
        {
            moveDirection *= baseSpeed * Time.deltaTime;

            float rotationY = transform.eulerAngles.y * Mathf.PI / 180;

            //Allows the user to move around without changing in y height
            Vector3 moveVal = new Vector3(moveDirection.x*Mathf.Cos(rotationY) + moveDirection.y*Mathf.Sin(rotationY),0,
            moveDirection.y*Mathf.Cos(rotationY)-moveDirection.x*Mathf.Sin(rotationY));
            
            transform.position += moveVal;
        }
        else
        {
            int temp = curPos;
            if (moveDirection.x < 0)
            {
                curPos --;
            }
            else if (moveDirection.x > 0)
            {
                curPos ++;
            }

            if (curPos >= newPositions.Count)
            {
                curPos = curPos - newPositions.Count;
            }
            else if (curPos < 0)
            {
                curPos = newPositions.Count + curPos;
            }
            if (temp != curPos)
            {
                if (isZero | curTime - switchCooldown >= 0)
                {
                    transform.position = newPositions[curPos];
                    isZero = false;
                    curTime = 0f;
                    return true; 
                }
                else if (curTime - switchCooldown < 0)
                {
                    curTime += Time.deltaTime;
                    curPos = temp;
                }
            }
            else if (!isZero)
            {
                isZero = true;
            }
            
        }
        return false;
    }

    void lookAtObject(Transform obj)
    {
        transform.LookAt(obj);
        origAngles = transform.eulerAngles;
        currentEulerAngles = Vector3.zero;
    }
    
    // Update is called once per frame
    void Update()
    {
        bool updateLook;
        updateLook = movementController();
        updateAngle(updateLook);
        
        
    }
}
