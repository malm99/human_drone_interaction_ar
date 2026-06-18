using UnityEngine;

public class A_Levitate : MonoBehaviour
{
    public float amplitud;     // Cuánto sube y baja
    public float velocidad;      // Qué tan rápido oscila

    private Vector3 posicionInicial;

    void OnEnable()
    {
        posicionInicial = gameObject.transform.localPosition;
        Debug.Log("Posición: " + posicionInicial);
    }

void Update()
{
    float offsetY = Mathf.Sin(Time.time * velocidad) * amplitud;
    float offsetX = Mathf.Cos(Time.time * velocidad * 0.5f) * (amplitud * 0.2f); // más sutil

    gameObject.transform.localPosition = new Vector3(
        posicionInicial.x + offsetX,
        posicionInicial.y + offsetY,
        posicionInicial.z
    );
    
}

}
