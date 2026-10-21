public readonly struct PreCastParryReservation
{
    public readonly PreCastParryController Controller;
    public readonly int RequestId;
    public readonly int ReservationId;
    public bool IsValid => Controller != null && RequestId > 0 && ReservationId > 0;

    public PreCastParryReservation(PreCastParryController controller, int requestId, int reservationId)
    {
        Controller = controller;
        RequestId = requestId;
        ReservationId = reservationId;
    }
}
