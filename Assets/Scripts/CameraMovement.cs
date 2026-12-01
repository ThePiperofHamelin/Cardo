using System;
using System.Threading;
using NUnit.Framework.Internal;
using UnityEngine;
using UnityEngine.InputSystem;

public class CameraMovement : MonoBehaviour
{
    //Requirements are for the camera to have a rigidbody component
    public InputActionReference movement;
    public InputActionReference sprint;
    public float baseSpeed = 10f;
    public float sprintMultiplier = 1.5f;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
    }

    // Update is called once per frame
    void Update()
    {
        Controller();
    }

    void Controller()
    {
        Vector2 moveDirection = movement.action.ReadValue<Vector2>();
        moveDirection *= baseSpeed * Time.deltaTime;
        if (sprint.action.IsPressed())
        {
            moveDirection *= sprintMultiplier;
        }
        
        transform.position += Vector3.forward * moveDirection.y + transform.right * moveDirection.x;
    }
}
