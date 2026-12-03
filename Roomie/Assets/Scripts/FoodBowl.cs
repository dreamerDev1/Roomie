using UnityEngine;


public class FoodBowl : MonoBehaviour
{
    [SerializeField] private GameObject food;    

    public float Amount { get; private set; }
    public bool HasFood => gameObject.activeSelf && Amount > 0.01f;

    private Vector3 _foodScale;

    private void Awake()
    {
        _foodScale = food.transform.localScale;
        gameObject.SetActive(false);
    }

    public void PlaceAndFill(Vector3 position)
    {
        transform.position = position;
        gameObject.SetActive(true);
        Amount = 1f;
        food.SetActive(true);
        food.transform.localScale = _foodScale;
    }

    public void Consume(float amount)
    {
        Amount = Mathf.Max(0f, Amount - amount);
        food.transform.localScale = _foodScale * Mathf.Lerp(0.35f, 1f, Amount);
        if (Amount <= 0.01f) food.SetActive(false);
    }
}
