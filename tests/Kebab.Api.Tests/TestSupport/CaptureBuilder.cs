namespace Kebab.TestSupport;

/// <summary>
/// The one steps.json literal shared by the API and Application suites; every
/// test builds its capture here instead of repeating the raw JSON.
/// </summary>
public static class CaptureBuilder
{
    public static string Json(
        string slug,
        string? runId = null,
        string overview = "How to file.",
        string screenshot = "01-list.png")
    {
        var sourceRun = runId is null ? "" : $"\"sourceRunId\": \"{runId}\",";
        return $$"""
        {
          "title": "Reporting an Incident",
          "audience": "Facility staff",
          "slug": "{{slug}}",
          "category": "incident-reporting",
          "version": "1.0",
          "lastReviewed": "2026-06-25",
          "overview": "{{overview}}",
          {{sourceRun}}
          "steps": [{ "label": "Open the list", "screenshotFilename": "{{screenshot}}" }]
        }
        """;
    }
}
