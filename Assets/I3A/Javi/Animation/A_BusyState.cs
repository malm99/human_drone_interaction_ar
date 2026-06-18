using UnityEngine;

public class A_BusyState : MonoBehaviour
{
    public Color busyColor = new Color(1f, 0.5f, 0f); // Naranja
    public Color idleColor = Color.green; // Verde fosforescente
    public bool isBusy = false;
    private Material matComp;

    void Awake()
    {
        // Obt�n el material del Renderer
        Renderer renderer = GetComponent<Renderer>();
        if (renderer != null)
        {
            matComp = renderer.material;
            matComp.EnableKeyword("_EMISSION"); // Activa la emisi�n
        }
        else
        {
            Debug.LogError("No se encontr� un Renderer en este objeto.");
        }
    }

    void Update()
    {
        // Detecta si la tecla "O" est� presionada
        isBusy = Input.GetKey(KeyCode.O);

        if (matComp != null)
        {
            if (isBusy)
            {
                // Cambia el material al color naranja cuando est� "ocupado"
                matComp.color = busyColor;
                matComp.SetColor("_EmissionColor", busyColor);
            }
            else
            {
                // Cambia el material al color verde fosforescente cuando no est� ocupado
                matComp.color = idleColor;
                matComp.SetColor("_EmissionColor", idleColor * 2f); // Intensifica el verde para mayor brillo
            }
        }
    }
}
