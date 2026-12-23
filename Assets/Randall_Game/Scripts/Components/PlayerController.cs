using System;
using System.Collections.Generic;
using System.Numerics;
using Unity.Cinemachine;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;
using Vector2 = UnityEngine.Vector2;
using Vector3 = UnityEngine.Vector3;

public class PlayerController : LiquidCharacter
{

    public float hurtTimeout;
    public float hurtTimeoutRemaining;

    Controls.PlayerMovementActions Actions => gameManager.controls.PlayerMovement;

    public Vector2 movement;

    public VCamList cameras;
    [Serializable] public struct VCamList
    {
        public CinemachineCamera general;
        public CinemachineCamera underground;
        public CinemachineCamera jumping;
    }

    [Tooltip("Stores held items.\nShould be an empty object that is a child of the player.")]
    public Transform inventoryObj;

    public List<PickupObject> inventory = new();

    [SerializeField] float groundCamKeepVisibleDist = 1;
    [SerializeField] float groundCamMaxSearch = 3;
    [SerializeField] float groundCamMaxMove = 3;

    Camera mainCamera;


    void EnableInput()
    {
        Actions.Enable();
    }

    void DisableInput()
    {
        Actions.Disable();
        movement = Vector2.zero;
    }

    public override bool Hurt()
    {
        if (hurtTimeoutRemaining > 0)
            return false;
        hurtTimeoutRemaining = hurtTimeout;
        return AddHealth(-1);
    }

    public override void Die()
    {
        gameManager.LevelFailed();
        Destroy(gameObject);
    }



    void OnEnable() =>
        EnableInput();
    void OnDisable() =>
        DisableInput();

    public override void Awake()
    {
        mainCamera = Camera.main;
        if (inventoryObj == null) {
            Debug.LogWarning("PlayerController: inventory not set, using self as inventory by default");
            inventoryObj = transform;
        }
        cameras.general.Prioritize();
        base.Awake();
    }

    void OnTriggerEnter2D(Collider2D collider)
    {

        if (collider.gameObject.TryGetComponent(out StateChangingObject stateChanger))
            stateChanger.WaitingToStart(this);

        else if (collider.gameObject.CompareTag("Door")) {
            hurtTimeoutRemaining = 3000;
            DisableInput();
            movement = Vector2.right;
            gameManager.LevelComplete();
        }
    }

    void OnTriggerStay2D(Collider2D collider)
    {
        if (collider.gameObject.CompareTag("Puddle")) {
            bool healthChanged = AddHealth(1);
            if (healthChanged)
                Destroy(collider.gameObject); // only delete the puddle if it actually increased our health (not if we are already at max)
        }

        else if (collider.gameObject.TryGetComponent(out CarnivorousPlant plant) && collider == plant.headCollider)
            plant.Bite(this);

        else if (collider.gameObject.CompareTag("Roots"))
            Hurt();

        else if (collider.gameObject.layer == LayerMask.NameToLayer("EthanolFire"))
            Hurt();

        else if (collider.gameObject.CompareTag("Fire"))
            Hurt();
        else if (collider.gameObject.CompareTag("PickupObject")) {
            PickupObject pickupObject = collider.gameObject.GetComponent<PickupObject>();
            pickupObject.PickUp(this);
        }
    }

    void OnTriggerExit2D(Collider2D collider)
    {
        if (collider.gameObject.TryGetComponent(out StateChangingObject stateChanger))
            stateChanger.CancelBeforeStarted(this);
    }


    public override void FixedUpdate()
    {
        base.FixedUpdate();

        if (Actions.Move2D.enabled)
            movement = Actions.Move2D.ReadValue<Vector2>();
        else if (Actions.Sideways.enabled)
            movement = new Vector2(Actions.Sideways.ReadValue<float>(), 0);

        if (hurtTimeoutRemaining > 0)
            hurtTimeoutRemaining -= Time.fixedDeltaTime;


        if (movement.x < 0 && assets[(int)CurrentMode].flippable)
            spriteRenderer.flipX = true;
        else if (movement.x > 0 && assets[(int)CurrentMode].flippable)
            spriteRenderer.flipX = false;

        if (ModeData.doesJump && Actions.Jump.IsPressed() && IsOnGround()) {
            Jump();
        }

        switch (CurrentMode)
        {
            case ModesEnum.Liquid:
            case ModesEnum.Jelly:
                rb.linearVelocityX = movement.x * movementSpeed;
                break;

            case ModesEnum.Ice:
                if (movement.x != 0)
                    rb.linearVelocityX = movement.x * movementSpeed;
                break;

            case ModesEnum.Cloud:
            case ModesEnum.LiquidUnderground:
                if (movement.x != 0) // we want to control the speed directly, but we don't want to stop instantly, when flying.
                    rb.linearVelocityX = movement.x * movementSpeed;
                if (movement.y != 0)
                    rb.linearVelocityY = movement.y * movementSpeed;
                break;
        }


        bool onPorousGround = groundCheck.CheckGround(GroundLayers)
                              && gameManager.IsPorousGround((Vector2)transform.position + Vector2.down);

        // Liquid -> to Liquid_Underground
        if (CurrentMode is ModesEnum.Liquid or ModesEnum.LiquidUnderground or ModesEnum.Jelly
            && Actions.Down.IsPressed() && onPorousGround)
        {
            for (int i = inventory.Count - 1; i >= 0; i--)
            {
                PickupObject item = inventory[i];
                item.Drop(this);
            }

            if (CurrentMode != ModesEnum.LiquidUnderground) {
                CurrentMode = ModesEnum.LiquidUnderground;
                cameras.underground.Prioritize();

            }
        }
        // Liquid_Underground -> Liquid
        else if (CurrentMode == ModesEnum.LiquidUnderground
                 && gameManager.GetMaterial((Vector2)transform.position) == GroundMaterial.None) {
            CurrentMode = ModesEnum.Liquid;
            cameras.general.Prioritize();

        }


        if (CurrentMode is ModesEnum.Liquid or ModesEnum.Ice or ModesEnum.Jelly)
        {
            Vector2 topLeft = mainCamera.ViewportToWorldPoint(new Vector3(0, 1));
            Vector2 bottomLeft = mainCamera.ViewportToWorldPoint(new Vector3(0, 0));
            Vector2 topRight = mainCamera.ViewportToWorldPoint(new Vector3(1, 1));
            Vector2 bottomRight = mainCamera.ViewportToWorldPoint(new Vector3(1, 0));

            CinemachinePositionComposer generalComposer = (CinemachinePositionComposer)cameras.general.GetCinemachineComponent(CinemachineCore.Stage.Body);

            RaycastHit2D hit = Physics2D.Linecast(topLeft, bottomLeft + (groundCamMaxSearch * Vector2.down), GroundLayers);
            if (hit)
            {
                (float w, float h) = generalComposer.Composition.DeadZone.Size;

                Vector2 min = mainCamera.ViewportToWorldPoint(new(
                    0.5f + generalComposer.Composition.ScreenPosition.x - w * 0.5f,
                    0.5f - generalComposer.Composition.ScreenPosition.y - h * 0.5f));
                Vector2 max = mainCamera.ViewportToWorldPoint(new(min.x + w, min.y + h));


                gameManager.DrawGizmos(() => {
                    Gizmos.color = Color.red;
                    Gizmos.DrawLine(min, max);
                });



                // Rect cameraSoftBounds = new() {
                //     size = generalComposer.Composition.DeadZone.Size,
                //     center = new(
                //         0.5f + generalComposer.Composition.ScreenPosition.x,
                //         0.5f - generalComposer.Composition.ScreenPosition.y )
                // };
                //
                // Rect boundsWorld = new Rect() { min = mainCamera.ViewportToWorldPoint(cameraSoftBounds.min),
                //     max = mainCamera.ViewportToWorldPoint(cameraSoftBounds.max) };


                float targetBottomLeft = bottomLeft.y + ( min.y - transform.position.y);
                float distance = hit.point.y - bottomLeft.y + groundCamKeepVisibleDist - generalComposer.TargetOffset.y;
                // generalComposer.TargetOffset.y
                // Debug.Log($"move {distance}");

                // if (move.y > -seeGround || move.y < seeGround)
                    // generalComposer.TargetOffset.y += move.y * .1f;
                // else if (move.y < -seeGround)
                // {
                //     generalComposer.TargetOffset.y = seeGround;
                // }
            }
        }
    }
}
/*
public class Inventory : MonoBehaviour
{
    List<Item> items;

    public void DropAll()
    {
        items.RemoveAll(item => {
            OnDrop(item);
            return true;
        });
    }
    public void DropAll(Predicate<Item> match)
    {
        items.RemoveAll(item => {
            OnDrop(item);
            return match(item);
        });
    }
    void Drop(Item item)
    {
        items.Remove(item);
        OnDrop(item);
    }

    void OnDrop(Item item)
    {
        item.owner = null;
        item.rb.gravityScale = item.gravityScale;
    }
}

public class Item : MonoBehaviour
{
    public GameObject owner;
    public Rigidbody2D rb;

    public float gravityScale;
}
*/
