using ServiceCentre.Domain.Users;

namespace ServiceCentre.Domain.Tickets;

public class Payment
{
    private Payment() { }

    internal Payment(decimal amount, PaymentMethod method, DateTime paidAt, int receivedByUserId)
    {
        Amount = amount;
        Method = method;
        PaidAt = paidAt;
        ReceivedByUserId = receivedByUserId;
    }

    public int Id { get; private set; }
    public int TicketId { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public DateTime PaidAt { get; private set; }
    public int ReceivedByUserId { get; private set; }
    public User? ReceivedBy { get; private set; }
}
