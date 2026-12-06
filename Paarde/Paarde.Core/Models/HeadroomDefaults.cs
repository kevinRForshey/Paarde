namespace Paarde.Core.Models;

// specs/headroom-setup-flow: where Paarde expects the Headroom proxy. 8787 is the CLI's own
// default (`headroom proxy`, `headroom wrap`, `headroom deploy` all use it), so a proxy the user
// started themselves is found without any configuration.
public static class HeadroomDefaults
{
    public const int ProxyPort = 8787;

    public static string ProxyBaseUrl(int port) => $"http://127.0.0.1:{port}";
}
