using Gateway.Domain.Devices;
using Gateway.Domain.Tenancy;

namespace Gateway.Domain.Tests;

public class DeviceSecretsTests
{
    [Fact]
    public void NewEnrollmentCode_is_six_digits()
    {
        for (var i = 0; i < 20; i++)
        {
            var code = DeviceSecrets.NewEnrollmentCode();
            Assert.Equal(6, code.Length);
            Assert.True(code.All(char.IsDigit), code);
        }
    }

    [Fact]
    public void Hash_is_stable_not_plaintext_and_length_64()
    {
        const string value = "483920";
        var hash = DeviceSecrets.Hash(value);

        Assert.Equal(64, hash.Length);
        Assert.NotEqual(value, hash);
        Assert.Equal(hash, DeviceSecrets.Hash(value));
        Assert.True(hash.All(c => char.IsAsciiHexDigit(c)), hash);
    }
}

public class LocationKeysTests
{
    [Fact]
    public void New_is_url_safe_and_unique()
    {
        var first = LocationKeys.New();
        var second = LocationKeys.New();

        Assert.InRange(first.Length, 32, 200);
        Assert.Matches("^[A-Za-z0-9_-]+$", first);
        Assert.NotEqual(first, second);
    }
}

public class DeviceFunctionCatalogTests
{
    [Fact]
    public void Catalog_includes_accept_and_availability()
    {
        Assert.Contains(DeviceFunctionCatalog.All, d => d.Flag == DeviceFunction.AcceptOrder);
        Assert.Contains(DeviceFunctionCatalog.All, d => d.Flag == DeviceFunction.ManageAvailability);
        Assert.Equal(Enum.GetValues<DeviceFunction>().Where(f => f != DeviceFunction.None).Count(), DeviceFunctionCatalog.All.Count);
    }
}
