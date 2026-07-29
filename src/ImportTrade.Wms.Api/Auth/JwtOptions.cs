namespace ImportTrade.Wms.Api.Auth;

public class JwtOptions
{
    public string Issuer { get; set; } = "import-trade-wms";
    public string Audience { get; set; } = "import-trade-wms";
    public string SigningKey { get; set; } = null!;
    public int AccessTokenLifetimeMinutes { get; set; } = 720;
}
