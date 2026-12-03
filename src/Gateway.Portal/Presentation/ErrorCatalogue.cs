namespace Gateway.Portal.Presentation;

/// <summary>
/// Plain-language explanation and next step for failure codes and known POS messages
/// (UX-REVIEW.md item 5). Text only — it never changes what the gateway does. Add an
/// entry whenever onboarding teaches us a new one (docs/onboarding-learnings.md).
/// </summary>
public static class ErrorCatalogue
{
    // Known POS messages first: they are more specific than our own codes.
    private static readonly (string Match, string Hint)[] Messages =
    [
        ("Vendor ID out of range",
            "The till doesn't know our Pilot vendor. Ask Pilot deployment to deploy our vendor settings to this store."),
        ("could not create the user",
            "Pilot couldn't create the online-ordering waiter on this store. Ask Pilot support to fix the store's users."),
        ("Unauthorized",
            "Pilot rejected the API key. Test the connection on the store page, and replace the key if it was rotated."),
        ("timed out",
            "The POS didn't answer in time. Check the till is online (Pilot Store status) before retrying."),
    ];

    private static readonly Dictionary<string, string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pos_config_incomplete"] =
            "The store's POS connection is missing ids (Pilot vendor/site or GAAP node/location). Test the connection on the store page and save it.",
        ["unauthorized"] =
            "The POS rejected our credentials. Test the connection on the store page and replace the API key if needed.",
        ["pos_failure"] =
            "The POS returned an error. Read the POS message in the details, fix the cause, then retry from Order Harmony.",
        ["store_not_active"] =
            "The store isn't active, so the order wasn't sent. Activate or resume the store first.",
        ["unknown_location"] =
            "The location key on the order doesn't match a store. Check the key Order Harmony is using.",
        ["invalid_payload"] =
            "The order didn't pass validation. The details say which field.",
    };

    /// <summary>A next-step hint, or null when we have nothing better than the raw text.</summary>
    public static string? Explain(string? code, string? detail)
    {
        if (!string.IsNullOrWhiteSpace(detail))
        {
            foreach (var (match, hint) in Messages)
            {
                if (detail.Contains(match, StringComparison.OrdinalIgnoreCase))
                {
                    return hint;
                }
            }
        }

        return code is not null && Codes.TryGetValue(code, out var text) ? text : null;
    }
}
