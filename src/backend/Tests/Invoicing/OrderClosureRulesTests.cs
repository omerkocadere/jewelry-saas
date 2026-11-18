using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Closures;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// What ikas does to an order when the tenant cancels or refunds it, as seen in the dev store on 2026-10-20: a line
/// cancel leaves the order's status <c>CREATED</c>, a refund sets the payment <c>OVER_PAID</c> and never
/// <c>REFUNDED</c>. The rules therefore read the lines, not the payment.
/// </summary>
public class OrderClosureRulesTests
{
    private static IkasOrderClosureSnapshot Order(
        string status,
        IReadOnlyList<(string Status, decimal Quantity)> lines,
        string? packageStatus = null,
        DateTimeOffset? cancelledAt = null
    ) =>
        new("o-1", status, packageStatus, cancelledAt, [.. lines.Select(l => new IkasLineState(l.Status, l.Quantity))]);

    public static TheoryData<string, (string, decimal)[], OrderClosure?> Observed =>
        new()
        {
            // One of three lines refunded; ikas says so on the order.
            {
                "PARTIALLY_REFUNDED",
                [("REFUNDED", 1), ("DELIVERED", 2), ("DELIVERED", 1)],
                OrderClosure.PartiallyRefunded
            },
            { "REFUNDED", [("REFUNDED", 1), ("REFUNDED", 2), ("REFUNDED", 1)], OrderClosure.Refunded },
            // A line cancel leaves the order CREATED, so the line is the only witness.
            { "CREATED", [("FULFILLED", 1), ("UNFULFILLED", 3), ("CANCELLED", 1)], OrderClosure.PartiallyCancelled },
            {
                "CREATED",
                [
                    ("FULFILLED", 1),
                    ("CANCELLED", 1),
                    ("CANCELLED", 1),
                    ("CANCELLED", 1),
                    ("FULFILLED", 1),
                    ("CANCELLED", 2),
                ],
                OrderClosure.PartiallyCancelled
            },
            { "CREATED", [("CANCELLED", 1), ("CANCELLED", 2)], OrderClosure.Cancelled },
            { "CANCELLED", [], OrderClosure.Cancelled },
            // Everything closed, some refunded and some cancelled: the money went back, so it reads as refunded.
            { "CREATED", [("REFUNDED", 1), ("CANCELLED", 1), ("CANCELLED", 2)], OrderClosure.Refunded },
            // A request is not a closure until ikas settles it.
            { "CREATED", [("REFUND_REQUESTED", 1), ("CANCEL_REQUESTED", 1), ("RETURN_IN_TRANSIT", 1)], null },
            { "CREATED", [("DELIVERED", 1), ("DELIVERED", 2)], null },
        };

    [Theory]
    [MemberData(nameof(Observed))]
    public void TheDevStoreObservations_ReadAsTheirClosure(
        string status,
        (string, decimal)[] lines,
        OrderClosure? expected
    ) => Assert.Equal(expected, OrderClosureRules.Of(Order(status, lines)));

    [Fact]
    public void ACancelledAtMoment_IsACancellation_WhateverTheLinesSay() =>
        Assert.Equal(
            OrderClosure.Cancelled,
            OrderClosureRules.Of(
                Order(
                    "CREATED",
                    [("UNFULFILLED", 1)],
                    cancelledAt: new DateTimeOffset(2026, 10, 20, 9, 0, 0, TimeSpan.Zero)
                )
            )
        );

    [Theory]
    [InlineData("PARTIALLY_CANCELLED", "UNFULFILLED", OrderClosure.PartiallyCancelled)]
    [InlineData("PARTIALLY_REFUNDED", "UNFULFILLED", OrderClosure.PartiallyRefunded)]
    [InlineData("CREATED", "PARTIALLY_CANCELLED", OrderClosure.PartiallyCancelled)]
    [InlineData("CREATED", "PARTIALLY_REFUNDED", OrderClosure.PartiallyRefunded)]
    public void TheOrderOrItsPackageSayingPartly_IsPartlyEvenWithoutAClosedLine(
        string status,
        string package,
        OrderClosure expected
    ) => Assert.Equal(expected, OrderClosureRules.Of(Order(status, [("DELIVERED", 1), ("DELIVERED", 1)], package)));

    [Fact]
    public void ARefundedOrderWithNoLines_IsRefunded() =>
        Assert.Equal(OrderClosure.Refunded, OrderClosureRules.Of(Order("REFUNDED", [])));

    [Theory]
    [InlineData("CREATED")]
    [InlineData("DRAFT")]
    [InlineData("WAITING_UPSELL_ACTION")]
    [InlineData("REFUND_REQUESTED")]
    [InlineData("REFUND_REJECTED")]
    public void AnOrderNobodyClosed_IsNotClosed(string status) =>
        Assert.Null(OrderClosureRules.Of(Order(status, [("UNFULFILLED", 1)])));

    [Fact]
    public void StatusesAreComparedExactly() =>
        Assert.Null(OrderClosureRules.Of(Order("cancelled", [("cancelled", 1)])));
}
