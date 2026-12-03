namespace Gateway.Domain.Enums;

/// <summary>
/// Which POS a store's outbound <c>PosConnection</c> is wired to. Adding a third
/// POS means adding a value here plus a new adapter — the ports in
/// Gateway.Application don't change.
/// </summary>
public enum PosType
{
    Gaap,

    /// <summary>Pilot QA. Existing rows keep this value, so they stay on the UAT host.</summary>
    Pilot,

    /// <summary>Pilot production (<c>openapi.pilotlive.co.za</c>).</summary>
    PilotLive
}

public static class PosTypeExtensions
{
    public static bool IsPilot(this PosType posType) =>
        posType is PosType.Pilot or PosType.PilotLive;
}
