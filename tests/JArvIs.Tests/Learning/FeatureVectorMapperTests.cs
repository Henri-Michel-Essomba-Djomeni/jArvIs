using JArvIs.Learning;
using JArvIs.Learning.Dataset;

namespace JArvIs.Tests.Learning;

public sealed class FeatureVectorMapperTests
{
    private static Dictionary<string, float> BuildNamedSample()
    {
        var dict = new Dictionary<string, float>(StringComparer.Ordinal);
        for (var i = 0; i < FeatureSchema.Count; i++)
            dict[FeatureSchema.Names[i]] = (i + 1) * 0.5f;
        return dict;
    }

    [Fact]
    public void Map_PreservesFeatureSchemaNamesOrder()
    {
        var input = BuildNamedSample();

        var vector = FeatureVectorMapper.Map(input);

        Assert.Equal(FeatureSchema.Count, vector.Length);
        for (var i = 0; i < FeatureSchema.Count; i++)
            Assert.Equal(input[FeatureSchema.Names[i]], vector[i]);
    }

    [Fact]
    public void Map_MissingFeatureName_ThrowsClearArgumentException()
    {
        var input = BuildNamedSample();
        input.Remove("trusted_usb");

        var ex = Assert.Throws<ArgumentException>(() => FeatureVectorMapper.Map(input));

        Assert.Contains("trusted_usb", ex.Message);
    }

    [Fact]
    public void Map_UnknownFeatureName_ThrowsClearArgumentException()
    {
        var input = BuildNamedSample();
        input["unknown_feature"] = 1f;

        var ex = Assert.Throws<ArgumentException>(() => FeatureVectorMapper.Map(input));

        Assert.Contains("unknown_feature", ex.Message);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Map_NonFiniteValue_ThrowsArgumentException(float invalidValue)
    {
        var input = BuildNamedSample();
        input["files_per_minute"] = invalidValue;

        Assert.Throws<ArgumentException>(() => FeatureVectorMapper.Map(input));
    }
}
