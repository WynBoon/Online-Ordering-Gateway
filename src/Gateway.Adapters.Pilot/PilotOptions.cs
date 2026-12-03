using Gateway.Domain.Enums;

namespace Gateway.Adapters.Pilot;

public sealed class PilotOptions
{
    public const string SectionName = "Pilot";

    public string UatBaseUrl { get; set; } = "https://pilot-openapi-qa.azurewebsites.net";

    public string LiveBaseUrl { get; set; } = "https://openapi.pilotlive.co.za";

    /// <summary>Our own public base URL, used to build the callbackUrl we hand Pilot per
    /// order — e.g. "https://gateway-api.example.com". Same gateway for both Pilot hosts.</summary>
    public string CallbackBaseUrl { get; set; } = "";

    /// <summary>Refresh the JWT this long before its declared expiry.</summary>
    public TimeSpan TokenRefreshMargin { get; set; } = TimeSpan.FromMinutes(2);

    public string BaseUrlFor(PosType posType)
    {
        if (!posType.IsPilot())
        {
            throw new InvalidOperationException($"{posType} is not a Pilot environment.");
        }

        var url = posType == PosType.PilotLive ? LiveBaseUrl : UatBaseUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            var key = posType == PosType.PilotLive ? "Pilot:LiveBaseUrl" : "Pilot:UatBaseUrl";
            throw new InvalidOperationException($"{key} is not configured.");
        }

        return url.TrimEnd('/');
    }
}
