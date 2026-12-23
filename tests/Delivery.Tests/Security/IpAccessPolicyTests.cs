using System.Net;
using Delivery.Core.Entities;
using Delivery.Core.Security;

namespace Delivery.Tests.Security;

public class IpAccessPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    private static IpAccessEntry Entry(IpRole role, int? ttlHours = null, DateTimeOffset? expiresAt = null) => new()
    {
        Id = 1,
        IpAddress = "192.168.4.25",
        Role = role,
        Device = "Телефон",
        TtlHours = ttlHours,
        CreatedAt = Now.AddDays(-1),
        ExpiresAt = expiresAt,
    };

    [Fact]
    public void UnknownIp_IsDenied()
    {
        var decision = IpAccessPolicy.Evaluate(null, Now);

        Assert.False(decision.IsAllowed);
        Assert.Null(decision.Role);
        Assert.Equal(AccessDenialReason.UnknownIp, decision.DenialReason);
        Assert.Contains("отсутствует в списке", decision.DenialMessage);
    }

    [Fact]
    public void Localhost_WithoutEntry_IsAdminByDefault()
    {
        var decision = IpAccessPolicy.Evaluate(null, Now, isLocalhost: true);

        Assert.True(decision.IsAllowed);
        Assert.True(decision.IsAdmin);
        Assert.Equal(IpRole.Admin, decision.Role);
        Assert.Equal(AccessDenialReason.None, decision.DenialReason);
    }

    [Fact]
    public void DeniedEntry_IsDenied_EvenWithoutExpiry()
    {
        var decision = IpAccessPolicy.Evaluate(Entry(IpRole.Denied), Now);

        Assert.False(decision.IsAllowed);
        Assert.False(decision.IsClient);
        Assert.Equal(IpRole.Denied, decision.Role);
        Assert.Equal(AccessDenialReason.DeniedByList, decision.DenialReason);
        Assert.Contains("запрещён", decision.DenialMessage);
    }

    [Fact]
    public void ActiveAdminEntry_WithoutTtl_IsAllowedAsAdmin()
    {
        var decision = IpAccessPolicy.Evaluate(Entry(IpRole.Admin), Now);

        Assert.True(decision.IsAllowed);
        Assert.True(decision.IsAdmin);
        Assert.False(decision.IsClient);
        Assert.Equal(IpRole.Admin, decision.Role);
        Assert.Null(decision.DenialMessage);
    }

    [Fact]
    public void ActiveClientEntry_WithTtl_IsAllowedBeforeExpiry()
    {
        var entry = Entry(IpRole.Client, ttlHours: 24, expiresAt: Now.AddHours(1));

        var decision = IpAccessPolicy.Evaluate(entry, Now);

        Assert.True(decision.IsAllowed);
        Assert.True(decision.IsClient);
        Assert.False(decision.IsAdmin);
        Assert.Equal(IpRole.Client, decision.Role);
    }

    [Fact]
    public void ExpiredBinding_IsDenied_AndReportsExpiryTime()
    {
        var entry = Entry(IpRole.Client, ttlHours: 24, expiresAt: Now.AddMinutes(-1));

        var decision = IpAccessPolicy.Evaluate(entry, Now);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AccessDenialReason.Expired, decision.DenialReason);
        Assert.False(decision.IsClient);
        Assert.Contains("истёк", decision.DenialMessage);
        Assert.Contains("UTC", decision.DenialMessage);
    }

    [Fact]
    public void BindingExpiresExactlyAtNow_IsAlreadyExpired()
    {
        var entry = Entry(IpRole.Client, ttlHours: 1, expiresAt: Now);

        var decision = IpAccessPolicy.Evaluate(entry, Now);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AccessDenialReason.Expired, decision.DenialReason);
    }

    [Fact]
    public void BindingStillValidOneTickBeforeExpiry_IsAllowed()
    {
        var entry = Entry(IpRole.Client, ttlHours: 1, expiresAt: Now.AddTicks(1));

        var decision = IpAccessPolicy.Evaluate(entry, Now);

        Assert.True(decision.IsAllowed);
        Assert.Equal(AccessDenialReason.None, decision.DenialReason);
    }

    [Fact]
    public void KnownLocalhostEntry_IsEvaluatedByItsRoleAndTtl()
    {
        var clientEntry = Entry(IpRole.Client, ttlHours: 1, expiresAt: Now.AddHours(1));

        var allowed = IpAccessPolicy.Evaluate(clientEntry, Now, isLocalhost: true);
        var expired = IpAccessPolicy.Evaluate(Entry(IpRole.Admin, ttlHours: 1, expiresAt: Now.AddHours(-1)), Now, isLocalhost: true);

        Assert.True(allowed.IsAllowed);
        Assert.True(allowed.IsClient);
        Assert.False(expired.IsAllowed);
        Assert.Equal(AccessDenialReason.Expired, expired.DenialReason);
    }

    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1")]
    [InlineData("::1", "127.0.0.1")]
    [InlineData("::ffff:127.0.0.1", "127.0.0.1")]
    [InlineData("::ffff:192.168.4.25", "192.168.4.25")]
    [InlineData("192.168.4.47", "192.168.4.47")]
    public void Normalize_MapsLoopbackAndMappedAddresses(string input, string expected)
    {
        Assert.Equal(expected, IpAddressHelper.Normalize(IPAddress.Parse(input)));
    }

    [Fact]
    public void Normalize_NullAddress_ReturnsNull()
    {
        Assert.Null(IpAddressHelper.Normalize((IPAddress?)null));
        Assert.Null(IpAddressHelper.Normalize("not-an-ip"));
    }

    [Theory]
    [InlineData("192.168.4.25", true, "192.168.4.25")]
    [InlineData(" 127.0.0.1 ", true, "127.0.0.1")]
    [InlineData("0.0.0.0", true, "0.0.0.0")]
    [InlineData("255.255.255.255", true, "255.255.255.255")]
    [InlineData("192.168.04.25", false, "")]
    [InlineData("256.1.1.1", false, "")]
    [InlineData("192.168.4", false, "")]
    [InlineData("192.168.4.25.1", false, "")]
    [InlineData("192.168.4.a", false, "")]
    [InlineData("", false, "")]
    [InlineData(null, false, "")]
    public void TryParseIpv4_AcceptsOnlyStrictCanonicalIpv4(string? input, bool expected, string expectedCanonical)
    {
        var ok = IpAddressHelper.TryParseIpv4(input, out var canonical);

        Assert.Equal(expected, ok);
        Assert.Equal(expectedCanonical, canonical);
    }

    [Fact]
    public void IsLocalhost_RecognizesOnlyNormalizedLoopback()
    {
        Assert.True(IpAddressHelper.IsLocalhost("127.0.0.1"));
        Assert.False(IpAddressHelper.IsLocalhost("::1"));
        Assert.False(IpAddressHelper.IsLocalhost("192.168.4.25"));
        Assert.False(IpAddressHelper.IsLocalhost(null));
    }
}
