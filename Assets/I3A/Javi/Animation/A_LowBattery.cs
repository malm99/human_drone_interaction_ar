using UnityEngine;

public class A_LowBattery : MonoBehaviour
{
    public Color startColor = Color.red;
    public Color endColor = Color.black;
    [Range(0, 10)]
    public float speed = 1;

    private Material matComp;

    void Awake()
    {
        // Obtén el material del Renderer
        Renderer renderer = GetComponent<Renderer>();
        if (renderer != null)
        {
            matComp = renderer.material;
            matComp.EnableKeyword("_EMISSION"); // Activa la emisión si no está activada
        }
        else
        {
            Debug.LogError("No se encontró un Renderer en este objeto.");
        }
    }

    void Update()
    {
        if (matComp != null)
        {
            // Calcula el color interpolado
            Color lerpedColor = Color.Lerp(startColor, endColor, Mathf.PingPong(Time.time * speed, 1));

            // Cambia el color principal
            matComp.color = lerpedColor;

            // Cambia el color de emisión
            matComp.SetColor("_EmissionColor", lerpedColor);
        }
    }
}
