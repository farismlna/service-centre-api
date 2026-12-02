using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Inventory;
using ServiceCentre.Domain.Tickets;
using Shouldly;
using static ServiceCentre.UnitTests.Domain.TicketBuilder;

namespace ServiceCentre.UnitTests.Domain;

public class ServiceTicketTests
{
    // ---- Create ----

    [Fact]
    public void Create_starts_received_with_one_history_entry()
    {
        var ticket = Received();

        ticket.Status.ShouldBe(TicketStatus.Received);
        ticket.CreatedAt.ShouldBe(Now);
        ticket.LabourCost.ShouldBe(0m);
        var entry = ticket.History.ShouldHaveSingleItem();
        entry.FromStatus.ShouldBeNull();
        entry.ToStatus.ShouldBe(TicketStatus.Received);
        entry.ChangedByUserId.ShouldBe(CashierId);
    }

    // ---- Status transitions ----

    [Fact]
    public void Received_to_InProgress_without_technician_throws_technician_required()
    {
        var ticket = Received(technicianId: null);

        var ex = Should.Throw<DomainException>(() => ticket.ChangeStatus(TicketStatus.InProgress, CashierId, Now));

        ex.Code.ShouldBe("ticket.technician_required");
        ticket.Status.ShouldBe(TicketStatus.Received);
    }

    [Fact]
    public void Received_to_InProgress_with_technician_succeeds_and_adds_history()
    {
        var ticket = Received();

        ticket.ChangeStatus(TicketStatus.InProgress, TechnicianId, Now.AddHours(1), note: "Mulai dicek");

        ticket.Status.ShouldBe(TicketStatus.InProgress);
        ticket.History.Count.ShouldBe(2);
        var last = ticket.History.Last();
        last.FromStatus.ShouldBe(TicketStatus.Received);
        last.ToStatus.ShouldBe(TicketStatus.InProgress);
        last.ChangedByUserId.ShouldBe(TechnicianId);
        last.Note.ShouldBe("Mulai dicek");
    }

    [Fact]
    public void InProgress_to_Completed_sets_CompletedAt()
    {
        var ticket = InProgress();
        var doneAt = Now.AddHours(5);

        ticket.ChangeStatus(TicketStatus.Completed, TechnicianId, doneAt);

        ticket.Status.ShouldBe(TicketStatus.Completed);
        ticket.CompletedAt.ShouldBe(doneAt);
        ticket.History.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(TicketStatus.Received, TicketStatus.Completed)]
    [InlineData(TicketStatus.Received, TicketStatus.Received)]
    [InlineData(TicketStatus.Completed, TicketStatus.InProgress)]
    [InlineData(TicketStatus.Completed, TicketStatus.Cancelled)]
    [InlineData(TicketStatus.Cancelled, TicketStatus.Received)]
    [InlineData(TicketStatus.Cancelled, TicketStatus.InProgress)]
    [InlineData(TicketStatus.PickedUp, TicketStatus.Cancelled)]
    public void Invalid_transitions_throw_invalid_transition(TicketStatus from, TicketStatus to)
    {
        var ticket = InState(from);
        var historyBefore = ticket.History.Count;

        var ex = Should.Throw<DomainException>(() => ticket.ChangeStatus(to, CashierId, Now));

        ex.Code.ShouldBe("ticket.invalid_transition");
        ticket.Status.ShouldBe(from);
        ticket.History.Count.ShouldBe(historyBefore);
    }

    [Fact]
    public void ChangeStatus_to_PickedUp_throws_payment_required()
    {
        var ticket = Completed();

        var ex = Should.Throw<DomainException>(() => ticket.ChangeStatus(TicketStatus.PickedUp, CashierId, Now));

        ex.Code.ShouldBe("ticket.payment_required");
        ticket.Status.ShouldBe(TicketStatus.Completed);
    }

    [Fact]
    public void Cancel_returns_all_part_stock()
    {
        var ticket = InProgress();
        var part = Part(stock: 5);
        ticket.AddPart(part, 2, TechnicianId, Now.AddHours(1));
        part.Stock.ShouldBe(3);

        ticket.ChangeStatus(TicketStatus.Cancelled, CashierId, Now.AddHours(2));

        ticket.Status.ShouldBe(TicketStatus.Cancelled);
        part.Stock.ShouldBe(5);
        var movement = part.Movements.Last();
        movement.Type.ShouldBe(StockMovementType.TicketCancelled);
        movement.Quantity.ShouldBe(2);
        movement.StockAfter.ShouldBe(5);
        movement.Ticket.ShouldBeSameAs(ticket);
        movement.UserId.ShouldBe(CashierId);
    }

    // ---- Spare parts ----

    [Theory]
    [InlineData(TicketStatus.Received)]
    [InlineData(TicketStatus.Completed)]
    [InlineData(TicketStatus.Cancelled)]
    public void AddPart_when_not_InProgress_throws_not_editable(TicketStatus status)
    {
        var ticket = InState(status);
        var part = Part(stock: 5);

        var ex = Should.Throw<DomainException>(() => ticket.AddPart(part, 1, TechnicianId, Now.AddHours(1)));

        ex.Code.ShouldBe("ticket.not_editable");
        part.Stock.ShouldBe(5);
        part.Movements.Count.ShouldBe(1); // only the opening stock
    }

    [Fact]
    public void AddPart_records_usage_against_the_ticket()
    {
        var ticket = InProgress();
        var part = Part(stock: 5);

        ticket.AddPart(part, 2, TechnicianId, Now.AddHours(1));

        var movement = part.Movements.Last();
        movement.Type.ShouldBe(StockMovementType.UsedOnTicket);
        movement.Quantity.ShouldBe(-2);
        movement.StockAfter.ShouldBe(3);
        movement.Ticket.ShouldBeSameAs(ticket);
        movement.UserId.ShouldBe(TechnicianId);
        movement.OccurredAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void AddPart_more_than_stock_throws_insufficient_and_stock_unchanged()
    {
        var ticket = InProgress();
        var part = Part(stock: 1);

        var ex = Should.Throw<DomainException>(() => ticket.AddPart(part, 2, TechnicianId, Now.AddHours(1)));

        ex.Code.ShouldBe("stock.insufficient");
        part.Stock.ShouldBe(1);
        ticket.Parts.ShouldBeEmpty();
    }

    [Fact]
    public void AddPart_with_zero_quantity_throws() =>
        Should.Throw<ArgumentOutOfRangeException>(() => InProgress().AddPart(Part(), 0, TechnicianId, Now.AddHours(1)));

    [Fact]
    public void AddPart_copies_unit_price_snapshot()
    {
        var ticket = InProgress();
        var part = Part(price: 75_000m);

        var line = ticket.AddPart(part, 1, TechnicianId, Now.AddHours(1));
        part.Price = 90_000m; // price rises next month

        line.UnitPrice.ShouldBe(75_000m);
        line.Quantity.ShouldBe(1);
    }

    [Fact]
    public void RemovePart_restocks()
    {
        var ticket = InProgress();
        var part = Part(stock: 5);
        var line = ticket.AddPart(part, 2, TechnicianId, Now.AddHours(1));

        ticket.RemovePart(line.Id, TechnicianId, Now.AddHours(2));

        part.Stock.ShouldBe(5);
        ticket.Parts.ShouldBeEmpty();
        var movement = part.Movements.Last();
        movement.Type.ShouldBe(StockMovementType.ReturnedFromTicket);
        movement.Quantity.ShouldBe(2);
        movement.StockAfter.ShouldBe(5);
        movement.Ticket.ShouldBeSameAs(ticket);
    }

    [Fact]
    public void RemovePart_unknown_id_throws_part_not_found()
    {
        var ticket = InProgress();
        ticket.AddPart(Part(), 1, TechnicianId, Now.AddHours(1));

        Should.Throw<DomainException>(() => ticket.RemovePart(999, TechnicianId, Now.AddHours(2))).Code.ShouldBe("ticket.part_not_found");
    }

    [Fact]
    public void TotalAmount_sums_labour_and_parts()
    {
        var ticket = InProgress();
        ticket.AddPart(Part(price: 75_000m), 2, TechnicianId, Now.AddHours(1));
        ticket.UpdateDiagnosis("Ganti SSD", labourCost: 150_000m);

        ticket.TotalAmount.ShouldBe(300_000m);
    }

    // ---- Diagnosis and technician ----

    [Fact]
    public void UpdateDiagnosis_sets_text_and_labour_cost()
    {
        var ticket = Received();

        ticket.UpdateDiagnosis("Konektor charger longgar", 50_000m);

        ticket.Diagnosis.ShouldBe("Konektor charger longgar");
        ticket.LabourCost.ShouldBe(50_000m);
    }

    [Fact]
    public void UpdateDiagnosis_after_Completed_throws_not_editable() =>
        Should.Throw<DomainException>(() => Completed().UpdateDiagnosis("ubah", 1m)).Code.ShouldBe("ticket.not_editable");

    [Fact]
    public void UpdateDiagnosis_with_negative_labour_cost_throws() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Received().UpdateDiagnosis("x", -1m));

    [Fact]
    public void AssignTechnician_while_Received_allows_null()
    {
        var ticket = Received();

        ticket.AssignTechnician(null);

        ticket.TechnicianId.ShouldBeNull();
    }

    [Fact]
    public void AssignTechnician_while_InProgress_can_switch_technician()
    {
        var ticket = InProgress();

        ticket.AssignTechnician(8);

        ticket.TechnicianId.ShouldBe(8);
    }

    [Fact]
    public void AssignTechnician_null_while_InProgress_throws_technician_required() =>
        Should.Throw<DomainException>(() => InProgress().AssignTechnician(null)).Code.ShouldBe("ticket.technician_required");

    [Fact]
    public void AssignTechnician_after_Completed_throws_not_editable() =>
        Should.Throw<DomainException>(() => Completed().AssignTechnician(8)).Code.ShouldBe("ticket.not_editable");

    // ---- Payment ----

    [Fact]
    public void RecordPayment_requires_Completed() =>
        Should.Throw<DomainException>(() => InProgress().RecordPayment(0m, PaymentMethod.Cash, CashierId, Now))
            .Code.ShouldBe("ticket.invalid_transition");

    [Fact]
    public void RecordPayment_with_wrong_amount_throws_amount_mismatch()
    {
        var ticket = Completed(labourCost: 150_000m);

        var ex = Should.Throw<DomainException>(() => ticket.RecordPayment(100_000m, PaymentMethod.Cash, CashierId, Now));

        ex.Code.ShouldBe("payment.amount_mismatch");
        ticket.Status.ShouldBe(TicketStatus.Completed);
        ticket.Payment.ShouldBeNull();
    }

    [Fact]
    public void RecordPayment_with_exact_amount_sets_PickedUp_and_history()
    {
        var ticket = Completed(labourCost: 150_000m);
        var paidAt = Now.AddHours(4);

        var payment = ticket.RecordPayment(150_000m, PaymentMethod.Qris, CashierId, paidAt);

        payment.Amount.ShouldBe(150_000m);
        payment.Method.ShouldBe(PaymentMethod.Qris);
        payment.ReceivedByUserId.ShouldBe(CashierId);
        ticket.Payment.ShouldBe(payment);
        ticket.Status.ShouldBe(TicketStatus.PickedUp);
        ticket.PickedUpAt.ShouldBe(paidAt);
        ticket.History.Last().ToStatus.ShouldBe(TicketStatus.PickedUp);
    }

    [Fact]
    public void RecordPayment_zero_total_with_zero_amount_succeeds_and_sets_PickedUp()
    {
        var ticket = Completed(labourCost: 0m);

        ticket.RecordPayment(0m, PaymentMethod.Cash, CashierId, Now);

        ticket.Status.ShouldBe(TicketStatus.PickedUp);
    }

    [Fact]
    public void Second_payment_throws_invalid_transition()
    {
        var ticket = InState(TicketStatus.PickedUp);

        Should.Throw<DomainException>(() => ticket.RecordPayment(0m, PaymentMethod.Cash, CashierId, Now))
            .Code.ShouldBe("ticket.invalid_transition");
    }
}
