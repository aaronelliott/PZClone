using UnityEngine;

namespace Game.Inventory
{
    [RequireComponent(typeof(Collider))]
    public class ItemPickup : MonoBehaviour
    {
        [SerializeField] private ItemDefinition item;
        [SerializeField] private int quantity = 1;
        [SerializeField] private string playerTag = "Player";

        private void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag(playerTag))
            {
                return;
            }

            Inventory inventory = other.GetComponentInParent<Inventory>();
            if (inventory == null)
            {
                return;
            }

            int leftover = inventory.AddItem(item, quantity);
            int pickedUp = quantity - leftover;

            if (pickedUp <= 0)
            {
                return; // inventory full, nothing taken
            }

            quantity = leftover;
            if (quantity <= 0)
            {
                Destroy(gameObject);
            }
        }
    }
}
