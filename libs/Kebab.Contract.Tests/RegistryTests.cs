using System.Text.Json;
using System.Text.Json.Nodes;
using Kebab.Contract;

namespace Kebab.Contract.Tests;

public sealed class RegistryTests
{
    [Fact]
    public void Parses_level_and_status_from_the_bundled_standards_registry()
    {
        var standards = Registries.Bundled().Standards;

        var superseded = standards.Provision("ncqa-cra-2025:CR-1.C-system-controls-pre-2025");
        Assert.NotNull(superseded);
        Assert.Equal(ProvisionStatus.Superseded, superseded!.Status);
        Assert.Equal(ProvisionLevel.Element, superseded.Level);

        var current = standards.Provision("soc2-2017:CC6.1");
        Assert.NotNull(current);
        Assert.Equal(ProvisionStatus.Current, current!.Status);
        Assert.Equal(ProvisionLevel.Criterion, current.Level);
    }

    [Fact]
    public void Falls_back_to_standard_and_current_for_unknown_level_or_status()
    {
        var registry = StandardsRegistry.FromJson(
            """
            {
              "disclaimer": "For orientation only.",
              "programs": [],
              "provisions": [
                {
                  "ref": "prog:one",
                  "programId": "prog",
                  "provisionId": "one",
                  "level": "galaxy",
                  "title": "Unknown level",
                  "summary": "Level value the parser has never seen.",
                  "status": "mystery"
                },
                {
                  "ref": "prog:two",
                  "programId": "prog",
                  "provisionId": "two",
                  "title": "Missing level and status",
                  "summary": "No level or status fields at all."
                }
              ]
            }
            """);

        foreach (var reference in new[] { "prog:one", "prog:two" })
        {
            var provision = registry.Provision(reference);
            Assert.NotNull(provision);
            Assert.Equal(ProvisionLevel.Standard, provision!.Level);
            Assert.Equal(ProvisionStatus.Current, provision.Status);
        }
    }

    [Fact]
    public void Serves_one_cached_instance_of_the_bundled_registries() =>
        Assert.Same(Registries.Bundled(), Registries.Bundled());

    [Fact]
    public void Accepts_a_citation_of_a_superseded_provision()
    {
        // Deliberate: superseded provisions keep older citations resolvable, so
        // citing one stays valid even though the registry knows it is superseded.
        var capture = JsonNode.Parse(
            """
            {
              "title": "Reporting an Incident",
              "audience": "Facility staff",
              "slug": "reporting-an-incident",
              "category": "incident-reporting",
              "version": "1.0",
              "lastReviewed": "2026-06-25",
              "overview": "How to file an incident report.",
              "standards": [
                { "ref": "ncqa-cra-2025:CR-1.C-system-controls-pre-2025", "claim": "supports" }
              ],
              "steps": [{ "label": "Open the list", "screenshotFilename": "01-list.png" }]
            }
            """)!;

        var article = StepsValidator.Validate(JsonDocument.Parse(capture.ToJsonString()).RootElement.Clone());

        Assert.Equal("ncqa-cra-2025:CR-1.C-system-controls-pre-2025", article.Standards![0].Reference);
    }
}
