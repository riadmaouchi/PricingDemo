using System.Collections.Concurrent;
using Quoting.Entities;
using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class OrderEntryForTests(IVenueOrderEntry simulated) : IVenueOrderEntry
{
    private static readonly ConcurrentDictionary<(string Underlying, string Venue), ChildOrderReport?> Answers = new();
    private static readonly ConcurrentDictionary<(string Underlying, string Venue), bool> Silent = new();
    private static readonly ConcurrentQueue<(string Underlying, ChildOrder Order)> Sent = new();

    public static IReadOnlyList<ChildOrder> SentOn(string underlying) => [.. Sent.Where(sent => sent.Underlying == underlying).Select(sent => sent.Order)];

    public static void KeepSilent(string underlying, string venue) => Silent[(underlying, venue)] = true;

    public static void Answer(string underlying, string venue, ChildOrderReport report)
    {
        Answers[(underlying, venue)] = report;
        Silent.TryRemove((underlying, venue), out _);
    }

    public Task<ChildOrderReport?> SendAsync(string underlyingSymbol, HedgeSide side, ChildOrder order)
    {
        Sent.Enqueue((underlyingSymbol, order));
        return Silent.ContainsKey((underlyingSymbol, order.Venue)) ? throw new TimeoutException($"{order.Venue} did not answer.")
            : Answers.TryGetValue((underlyingSymbol, order.Venue), out var report) ? Task.FromResult(report)
            : simulated.SendAsync(underlyingSymbol, side, order);
    }

    public Task<ChildOrderReport?> FindAsync(string underlyingSymbol, ChildOrder order) =>
        Task.FromResult(Silent.ContainsKey((underlyingSymbol, order.Venue)) ? null : Answers.GetValueOrDefault((underlyingSymbol, order.Venue)));
}
