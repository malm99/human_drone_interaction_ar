using UnityEngine;

public class SC_DroneState : MonoBehaviour
{
    public bool inMovement = false;
    public bool inAir = false;

    void Start()
    {

    }

    public void checkInAir()
    {
        inAir = true;
    }
    public void uncheckInAir()
    {
        inAir = false;
    }
    public void checkInMovement()
    {
        inMovement = true;
        GetComponentInChildren<A_BusyState>().isBusy = true;
    }
    public void uncheckInMovement()
    {
        inMovement = false;
        GetComponentInChildren<A_BusyState>().isBusy = false;
    }

}
