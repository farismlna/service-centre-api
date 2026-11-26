namespace ServiceCentre.Domain.Customers;

public class Customer
{
    public int Id { get; private set; }
    public required string Name { get; set; }
    public required string Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<Device> Devices { get; } = [];
}
