using UnityEngine;

public class DroneState : MonoBehaviour
{
    public bool enMovimiento = false;
    public bool enAire = false;

    void Start()
    {

    }

    public void marcarEnAire()
    {
        enAire = true;
    }
    public void desmarcarEnAire()
    {
        enAire = false;
    }
    public void marcarEnMovimiento()
    {
        enMovimiento = true;
        GetComponentInChildren<A_BusyState>().isBusy = true;
    }
    public void desmarcarEnMovimiento()
    {
        enMovimiento = false;
        GetComponentInChildren<A_BusyState>().isBusy = false;

    }

}
