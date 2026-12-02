using JArvIs.Intelligence.Explanation;

namespace JArvIs.Tests.Intelligence.Explanation;

public class LocalAddressGuardTests
{
    [Theory]
    [InlineData("http://localhost:11434/api/chat")]
    [InlineData("http://LOCALHOST:11434/api/chat")]
    [InlineData("http://127.0.0.1:11434/api/chat")]
    [InlineData("http://127.0.1.1:11434/api/chat")]
    [InlineData("http://[::1]:11434/api/chat")]
    [InlineData("http://10.0.2.2:11434/api/chat")]          // hôte vu depuis une VM VirtualBox
    [InlineData("http://172.16.0.5:11434/api/chat")]
    [InlineData("http://172.31.255.254:11434/api/chat")]
    [InlineData("http://192.168.56.1:11434/api/chat")]      // réseau hôte-seulement
    [InlineData("http://169.254.10.20:11434/api/chat")]
    [InlineData("https://192.168.1.10/api/chat")]
    [InlineData("http://[fd12:3456::1]:11434/api/chat")]
    [InlineData("http://[fe80::1]:11434/api/chat")]
    public void IsAllowed_AcceptsLoopbackAndPrivateAddresses(string endpoint)
    {
        Assert.True(LocalAddressGuard.IsAllowed(endpoint), endpoint);
    }

    [Theory]
    [InlineData("http://8.8.8.8:11434/api/chat")]
    [InlineData("http://203.0.113.50:11434/api/chat")]       // plage de documentation : publique pour jArvIs
    [InlineData("http://172.32.0.1:11434/api/chat")]         // juste au-dessus de 172.16.0.0/12
    [InlineData("http://172.15.0.1:11434/api/chat")]         // juste en dessous
    [InlineData("http://192.169.0.1:11434/api/chat")]
    [InlineData("http://11.0.0.1:11434/api/chat")]
    [InlineData("http://100.64.0.1:11434/api/chat")]
    [InlineData("http://[2001:4860:4860::8888]:11434/api/chat")]
    [InlineData("https://api.anthropic.com/v1/messages")]
    [InlineData("http://example.com:11434/api/chat")]
    [InlineData("http://localhost.example.com/api/chat")]
    [InlineData("http://monserveur/api/chat")]
    [InlineData("ftp://127.0.0.1/api/chat")]
    [InlineData("127.0.0.1:11434")]
    [InlineData("pas une adresse")]
    [InlineData("")]
    [InlineData(null)]
    public void IsAllowed_RefusesEverythingElse(string? endpoint)
    {
        Assert.False(LocalAddressGuard.IsAllowed(endpoint), endpoint);
    }

    [Fact]
    public void TryCheck_GivesAReasonForARefusal()
    {
        Assert.False(LocalAddressGuard.TryCheck("http://8.8.8.8/api/chat", out var publicReason));
        Assert.Contains("publique", publicReason);

        Assert.False(LocalAddressGuard.TryCheck("http://example.com/api/chat", out var nameReason));
        Assert.Contains("nom de domaine", nameReason);

        Assert.True(LocalAddressGuard.TryCheck("http://localhost:11434/api/chat", out var okReason));
        Assert.Equal(string.Empty, okReason);
    }
}
