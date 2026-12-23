using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public static class QuoteStreamActions
{
    public static QuoteStreamView WithActions(this QuoteStreamView view, bool isDeskHalted)
    {
        if (!Enum.TryParse<QuoteStreamStatus>(view.Status, out var status))
        {
            return view with { ClientActions = [], TraderActions = [] };
        }

        var situation = new RequestSituation(status, view.Bid is not null || view.Ask is not null, view.Legs.Length > 1, isDeskHalted);
        return view with
        {
            ClientActions = NamesOf(RequestActions.AllowedTo(RequestReader.Client, situation)),
            TraderActions = NamesOf(RequestActions.AllowedTo(RequestReader.Trader, situation)),
        };
    }

    private static string[] NamesOf(IReadOnlyList<RequestAction> actions) => [.. actions.Select(action => action.ToString())];
}
