namespace ServiceCentre.Domain.Customers;

public class Device
{
    public int Id { get; private set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public DeviceType Type { get; set; }
    public required string Brand { get; set; }
    public required string Model { get; set; }
    public string? SerialNumber { get; set; }
}
