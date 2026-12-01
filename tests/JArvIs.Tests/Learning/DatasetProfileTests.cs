using JArvIs.Learning;
using JArvIs.Learning.Dataset;

namespace JArvIs.Tests.Learning;

public sealed class DatasetProfileTests
{
    [Fact]
    public void Catalog_DefinesSixThreatsS1ToS6_AndSevenNormalsWithoutScenario()
    {
        var threatScenarios = DatasetProfileCatalog.ThreatProfiles
            .Select(p => p.Scenario)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[] { "S1", "S2", "S3", "S4", "S5", "S6" }, threatScenarios);
        Assert.DoesNotContain("S7", threatScenarios);

        Assert.Equal(4, DatasetProfileCatalog.StandardNormalProfiles.Count);
        Assert.Equal(3, DatasetProfileCatalog.HardNormalProfiles.Count);
        Assert.All(
            DatasetProfileCatalog.StandardNormalProfiles.Concat(DatasetProfileCatalog.HardNormalProfiles),
            p =>
            {
                Assert.False(p.Label);
                Assert.Null(p.Scenario);
            });
    }

    [Fact]
    public void AllProfiles_ProduceCoherentVectors_AndOverlappingClassRanges()
    {
        var rng = new Random(42);
        var normals = new List<TrainingExample>();
        var threats = new List<TrainingExample>();

        for (var i = 0; i < 80; i++)
        {
            foreach (var profile in DatasetProfileCatalog.AllProfiles)
            {
                var sample = profile.Sample(rng);
                AssertCoherent(sample);

                if (sample.Label)
                    threats.Add(sample);
                else
                    normals.Add(sample);
            }
        }

        // Chaque caractéristique doit avoir un recouvrement [min, max] entre Normal et Menace
        for (var i = 0; i < FeatureSchema.Count; i++)
        {
            var normalMin = normals.Min(e => e.Features[i]);
            var normalMax = normals.Max(e => e.Features[i]);
            var threatMin = threats.Min(e => e.Features[i]);
            var threatMax = threats.Max(e => e.Features[i]);

            Assert.True(
                normalMin <= threatMax && threatMin <= normalMax,
                $"Pas de recouvrement sur '{FeatureSchema.Names[i]}' : normal=[{normalMin}, {normalMax}], menace=[{threatMin}, {threatMax}].");
        }
    }

    internal static void AssertCoherent(TrainingExample example)
    {
        Assert.Equal(FeatureSchema.Count, example.Features.Count);

        var d01 = FeatureVectorMapper.GetByName(example.Features, "findings_d01");
        var d03 = FeatureVectorMapper.GetByName(example.Features, "findings_d03");
        var d09 = FeatureVectorMapper.GetByName(example.Features, "findings_d09");
        var distinct = FeatureVectorMapper.GetByName(example.Features, "distinct_modules");
        var maxSeverity = FeatureVectorMapper.GetByName(example.Features, "max_severity");
        var maxConfidence = FeatureVectorMapper.GetByName(example.Features, "max_confidence");
        var fromInternet = FeatureVectorMapper.GetByName(example.Features, "has_from_internet");
        var unsignedFlag = FeatureVectorMapper.GetByName(example.Features, "has_unsigned");
        var networkOrBadIp = FeatureVectorMapper.GetByName(example.Features, "has_network_or_bad_ip");
        var validSig = FeatureVectorMapper.GetByName(example.Features, "has_valid_signature");
        var filesPerMinute = FeatureVectorMapper.GetByName(example.Features, "files_per_minute");
        var trustedUsb = FeatureVectorMapper.GetByName(example.Features, "trusted_usb");

        var expectedDistinct = 0;
        for (var m = 0; m < FeatureSchema.ModuleCount; m++)
        {
            var count = example.Features[m];
            Assert.True(count >= 0f, $"findings_d0{m + 1} négatif.");
            if (count > 0f)
                expectedDistinct++;
        }

        Assert.Equal(expectedDistinct, distinct);
        Assert.InRange(maxSeverity, 0f, 4f);
        Assert.InRange(maxConfidence, 0f, 1f);
        Assert.True(fromInternet is 0f or 1f);
        Assert.True(unsignedFlag is 0f or 1f);
        Assert.True(networkOrBadIp is 0f or 1f);
        Assert.True(validSig is 0f or 1f);
        Assert.True(trustedUsb is 0f or 1f);
        Assert.True(filesPerMinute >= 0f);

        if (expectedDistinct == 0)
        {
            Assert.Equal(0f, maxSeverity);
            Assert.Equal(0f, maxConfidence);
        }

        if (fromInternet == 1f || unsignedFlag == 1f || validSig == 1f)
            Assert.True(d01 > 0f, "Les drapeaux D01 exigent findings_d01 > 0.");

        Assert.False(unsignedFlag == 1f && validSig == 1f, "has_unsigned et has_valid_signature ne peuvent pas être à 1 ensemble.");

        if (networkOrBadIp == 1f)
            Assert.True(d03 > 0f || d09 > 0f, "has_network_or_bad_ip exige findings_d03 > 0 ou findings_d09 > 0.");
    }
}
