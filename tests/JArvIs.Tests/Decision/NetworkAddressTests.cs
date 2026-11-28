using System.Net;
using JArvIs.Decision.Safety;

namespace JArvIs.Tests.Decision;

public class NetworkAddressTests
{
    [Theory]
    [InlineData("192.168.1.5", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    public void IsPublic_FollowsRule116(string address, bool expected) =>
        Assert.Equal(expected, NetworkAddress.IsPublic(IPAddress.Parse(address)));
}