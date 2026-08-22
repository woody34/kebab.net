using System.Text.Json;
using System.Text.Json.Nodes;
using Kebab.Contract;

namespace Kebab.Contract.Tests;

public sealed class ValidatorTests
{
    private static JsonElement ValidCapture() =>
        Parse(
            """
            {
              "title": "Reporting an Incident",
              "audience": "Facility staff",
              "slug": "reporting-an-incident",
              "category": "incident-reporting",
              "version": "1.0",
              "lastReviewed": "2026-06-25",
              "overview": "How to file an incident report.",
              "steps": [{ "label": "Open the list", "screenshotFilename": "01-list.png" }]
            }
            """);

    private static JsonNode NarratedVideo() =>
        JsonNode.Parse(
            """
            {
              "filename": "reporting-an-incident.mp4",
              "caption": "Full narrated walkthrough.",
              "narrated": true,
              "captionsFilename": "reporting-an-incident.vtt",
              "captionsLanguage": "en-US",
              "captionsLabel": "English",
              "provenance": {
                "adapterVersion": "1.0.0",
                "argoVersion": "0.38.1",
                "ttsEngine": "kokoro",
                "ttsModel": "kokoro-v1.0",
                "ttsModelRevision": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                "voice": "af_heart",
                "sourceFilename": "reporting-an-incident.raw.webm",
                "sourceSha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
              }
            }
            """)!;

    private static JsonElement WithField(string field, JsonNode? value)
    {
        var capture = JsonNode.Parse(ValidCapture().GetRawText())!.AsObject();
        if (value is null)
        {
            capture.Remove(field);
        }
        else
        {
            capture[field] = value;
        }

        return Parse(capture.ToJsonString());
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string RejectionOf(JsonElement capture)
    {
        var error = Assert.Throws<StepsValidationError>(() => StepsValidator.Validate(capture));
        return error.ErrorMessage;
    }

    private static void AssertRejects(JsonElement capture, string expected) =>
        Assert.Equal(expected, RejectionOf(capture));

    [Fact]
    public void Validator_accepts_a_capture_that_satisfies_every_rule()
    {
        var article = StepsValidator.Validate(ValidCapture());
        Assert.Equal("reporting-an-incident", article.Slug);
        Assert.Single(article.Steps);
    }

    [Fact]
    public void Validator_accepts_the_full_optional_contract()
    {
        var capture = JsonNode.Parse(ValidCapture().GetRawText())!.AsObject();
        capture["video"] = NarratedVideo();
        capture["featureFlag"] = "incident-reporting";
        capture["tags"] = JsonNode.Parse("""["rfx.internal","beta"]""");
        capture["relatedSlugs"] = JsonNode.Parse("""["closing-the-loop"]""");
        capture["standards"] = JsonNode.Parse("""[{"ref":"soc2-2017:CC8.1","claim":"supports"}]""");
        capture["steps"] = JsonNode.Parse(
            """
            [{
              "id": "open-the-list",
              "label": "Open the list",
              "screenshotFilename": "01-list.png",
              "narration": "Open the list.",
              "startMs": 0,
              "notifications": [{
                "channel": "email",
                "templateId": "documentrequest",
                "subject": "Please upload your documents",
                "recipientRole": "the provider",
                "payloadFilename": "01-1-email.json"
              }],
              "standards": [{ "ref": "ncqa-cra-2025:CRA-4.A", "claim": "enables" }]
            }]
            """);
        var article = StepsValidator.Validate(Parse(capture.ToJsonString()));
        Assert.Equal("open-the-list", article.Steps[0].Id);
    }

    [Fact]
    public void Validator_rejects_an_explicit_null_as_present_and_wrong()
    {
        var capture = JsonNode.Parse(ValidCapture().GetRawText())!.AsObject();
        capture["title"] = null;
        AssertRejects(Parse(capture.ToJsonString()), "Field \"title\" must be a non-empty string");
        capture = JsonNode.Parse(ValidCapture().GetRawText())!.AsObject();
        capture["featureFlag"] = null;
        AssertRejects(Parse(capture.ToJsonString()), "Field \"featureFlag\" must be a non-empty string");
    }

    [Fact]
    public void Validator_rejects_a_missing_or_malformed_required_field()
    {
        AssertRejects(Parse("\"not an object\""), "steps.json must be an object");
        AssertRejects(WithField("title", null), "Field \"title\" must be a non-empty string");
        AssertRejects(WithField("audience", "   "), "Field \"audience\" must be a non-empty string");
        AssertRejects(WithField("steps", new JsonArray()), "Field \"steps\" must be a non-empty array");
        AssertRejects(WithField("steps", JsonNode.Parse("""["not-an-object"]""")), "Step 0 must be an object");
        AssertRejects(
            WithField("steps", JsonNode.Parse("""[{"screenshotFilename":"01.png"}]""")),
            "Field \"steps[0].label\" must be a non-empty string");
        AssertRejects(
            WithField("steps", JsonNode.Parse("""[{"label":"Only a label"}]""")),
            "Field \"steps[0].screenshotFilename\" must be a non-empty string");
        AssertRejects(
            WithField("prerequisites", "foo"),
            "Field \"prerequisites\" must be an array of non-empty strings when present");
        AssertRejects(
            WithField("prerequisites", JsonNode.Parse("[42]")),
            "Field \"prerequisites\" must be an array of non-empty strings when present");
    }

    [Fact]
    public void Validator_rejects_a_path_unsafe_component()
    {
        AssertRejects(WithField("slug", "a/b"), "Field \"slug\" must contain only letters, digits, '.', '_', or '-'");
        AssertRejects(
            WithField("featureFlag", "incident reporting"),
            "Field \"featureFlag\" must contain only letters, digits, '.', '_', or '-'");
        AssertRejects(
            WithField("steps", JsonNode.Parse("""[{"label":"Open","screenshotFilename":"a b.png"}]""")),
            "Field \"steps[0].screenshotFilename\" must contain only letters, digits, '.', '_', or '-'");
        AssertRejects(
            WithField("steps", JsonNode.Parse("""[{"id":"open/request","label":"Open","screenshotFilename":"a.png"}]""")),
            "Field \"steps[0].id\" must contain only letters, digits, '.', '_', or '-'");
    }

    [Fact]
    public void Validator_rejects_a_reused_identity()
    {
        AssertRejects(
            WithField("tags", JsonNode.Parse("""["rfx.internal","rfx.internal"]""")),
            "Field \"tags[1]\" duplicates tag \"rfx.internal\"");
        AssertRejects(
            WithField(
                "steps",
                JsonNode.Parse(
                    """
                    [
                      {"id":"open-request","label":"Open","screenshotFilename":"a.png"},
                      {"id":"open-request","label":"Open again","screenshotFilename":"b.png"}
                    ]
                    """)),
            "Field \"steps[1].id\" duplicates \"open-request\"");
        AssertRejects(
            WithField(
                "steps",
                JsonNode.Parse(
                    """
                    [
                      {"label":"One","screenshotFilename":"01.png","notifications":[{"channel":"sms","recipientRole":"the provider","payloadFilename":"payload.json"}]},
                      {"label":"Two","screenshotFilename":"02.png","notifications":[{"channel":"sms","recipientRole":"the provider","payloadFilename":"payload.json"}]}
                    ]
                    """)),
            "Field \"steps[1].notifications[0].payloadFilename\" duplicates \"payload.json\"");
        AssertRejects(
            WithField(
                "standards",
                JsonNode.Parse(
                    """
                    [
                      {"ref":"soc2-2017:CC8.1","claim":"supports"},
                      {"ref":"soc2-2017:CC8.1","claim":"enables"}
                    ]
                    """)),
            "Field \"standards[1].ref\" duplicates \"soc2-2017:CC8.1\"");
    }

    [Fact]
    public void Validator_rejects_a_malformed_walkthrough_video()
    {
        AssertRejects(WithField("video", "nope"), "Field \"video\" must be an object when present");
        AssertRejects(
            WithField("video", JsonNode.Parse("""{"filename":"a b.webm"}""")),
            "Field \"video.filename\" must contain only letters, digits, '.', '_', or '-'");
        AssertRejects(
            WithField("video", JsonNode.Parse("""{"filename":"ok.webm","caption":"   "}""")),
            "Field \"video.caption\" must be a non-empty string when present");
        AssertRejects(
            WithField("video", JsonNode.Parse("""{"filename":"ok.webm","captionsFilename":"ok.vtt"}""")),
            "Field \"video.narrated\" must be true when narrated metadata is present");
    }

    [Fact]
    public void Validator_rejects_a_narrated_video_missing_its_contract()
    {
        var video = NarratedVideo().AsObject();
        video.Remove("captionsFilename");
        AssertRejects(WithField("video", video), "Field \"video.captionsFilename\" must name a .vtt file for narrated video");

        video = NarratedVideo().AsObject();
        video["captionsLanguage"] = "English (US)";
        AssertRejects(WithField("video", video), "Field \"video.captionsLanguage\" must be a BCP-47 language tag");

        video = NarratedVideo().AsObject();
        video["provenance"]!["ttsModelRevision"] = "main";
        AssertRejects(
            WithField("video", video),
            "Field \"video.provenance.ttsModelRevision\" must be a lowercase 40-character commit digest");

        video = NarratedVideo().AsObject();
        video["provenance"]!["sourceSha256"] = "ABC";
        AssertRejects(
            WithField("video", video),
            "Field \"video.provenance.sourceSha256\" must be a lowercase SHA-256 digest");
    }

    [Fact]
    public void Validator_rejects_a_narrated_step_without_narration_or_a_timing_anchor()
    {
        var capture = JsonNode.Parse(WithField("video", NarratedVideo()).GetRawText())!.AsObject();
        capture["steps"] = JsonNode.Parse("""[{"label":"Open","screenshotFilename":"01.png","startMs":0}]""");
        AssertRejects(Parse(capture.ToJsonString()), "Field \"steps[0].narration\" must be a non-empty string");

        capture = JsonNode.Parse(WithField("video", NarratedVideo()).GetRawText())!.AsObject();
        capture["steps"] = JsonNode.Parse("""[{"label":"Open","screenshotFilename":"01.png","narration":"Open the list."}]""");
        AssertRejects(Parse(capture.ToJsonString()), "Field \"steps[0].startMs\" is required for narrated video");
    }

    [Fact]
    public void Validator_rejects_a_malformed_timing_anchor()
    {
        AssertRejects(
            WithField("steps", JsonNode.Parse("""[{"label":"Open","screenshotFilename":"01.png","startMs":-1}]""")),
            "Field \"steps[0].startMs\" must be a finite number >= 0 when present");
        AssertRejects(
            WithField("steps", JsonNode.Parse("""[{"label":"Open","screenshotFilename":"01.png","startMs":"0"}]""")),
            "Field \"steps[0].startMs\" must be a finite number >= 0 when present");
    }

    [Fact]
    public void Validator_rejects_malformed_related_slugs()
    {
        AssertRejects(
            WithField("relatedSlugs", "closing-the-loop"),
            "Field \"relatedSlugs\" must be an array of slugs when present");
        AssertRejects(
            WithField("relatedSlugs", JsonNode.Parse("""["a/b"]""")),
            "Field \"relatedSlugs[0]\" must contain only letters, digits, '.', '_', or '-'");
        AssertRejects(
            WithField("relatedSlugs", JsonNode.Parse("""["reporting-an-incident"]""")),
            "Field \"relatedSlugs[0]\" must not reference the article's own slug");
        AssertRejects(
            WithField("relatedSlugs", JsonNode.Parse("""["closing-the-loop","closing-the-loop"]""")),
            "Field \"relatedSlugs[1]\" duplicates slug \"closing-the-loop\"");
    }

    [Fact]
    public void Validator_rejects_an_uncatalogued_or_leaky_notification()
    {
        AssertRejects(
            WithField(
                "steps",
                JsonNode.Parse(
                    """
                    [{
                      "label":"Open",
                      "screenshotFilename":"01.png",
                      "notifications":[{
                        "channel":"email",
                        "templateId":"not-a-real-template",
                        "recipientRole":"the provider",
                        "payloadFilename":"01-1-email.json"
                      }]
                    }]
                    """)),
            "Field \"steps[0].notifications[0].templateId\" names \"not-a-real-template\", which is not in the notification catalog — add it (with reader-facing copy) before capturing");
        AssertRejects(
            WithField(
                "steps",
                JsonNode.Parse(
                    """
                    [{
                      "label":"Open",
                      "screenshotFilename":"01.png",
                      "notifications":[{
                        "channel":"email",
                        "templateId":"documentrequest",
                        "recipientRole":"dev@rfx.me",
                        "payloadFilename":"01-1-email.json"
                      }]
                    }]
                    """)),
            "Field \"steps[0].notifications[0].recipientRole\" must be a role description, not an email address");
        AssertRejects(
            WithField(
                "steps",
                JsonNode.Parse(
                    """
                    [{
                      "label":"Open",
                      "screenshotFilename":"01.png",
                      "notifications":[{
                        "channel":"carrier-pigeon",
                        "recipientRole":"the provider",
                        "payloadFilename":"01-1.json"
                      }]
                    }]
                    """)),
            "Field \"steps[0].notifications[0].channel\" must be one of: email, sms, slack");
    }

    [Fact]
    public void Validator_rejects_an_unregistered_or_overreaching_citation()
    {
        AssertRejects(
            WithField("standards", JsonNode.Parse("""[{"ref":"ncqa-cra-2025:CRA-99","claim":"supports"}]""")),
            "Field \"standards[0].ref\" names \"ncqa-cra-2025:CRA-99\", which is not in the standards registry — register the provision (program + edition + paraphrased summary) before citing it");
        AssertRejects(
            WithField("standards", JsonNode.Parse("""[{"ref":"soc2-2017:CC8.1","claim":"complies-with"}]""")),
            "Field \"standards[0].claim\" must be one of: supports, enables, provides-evidence-for");
        AssertRejects(
            WithField("standards", JsonNode.Parse("""[{"ref":"not a ref","claim":"supports"}]""")),
            "Field \"standards[0].ref\" must be \"<programId>:<provisionId>\" (kebab program id, compact provision id)");
    }

    [Fact]
    public void Validator_reports_only_the_earliest_offender()
    {
        var capture = JsonNode.Parse(WithField("title", "").GetRawText())!.AsObject();
        capture["slug"] = "a/b";
        capture["steps"] = JsonNode.Parse("""[{"screenshotFilename":"01.png"}]""");
        AssertRejects(Parse(capture.ToJsonString()), "Field \"title\" must be a non-empty string");
    }

    [Fact]
    public void First_offender_message_names_the_offending_step_by_index()
    {
        AssertRejects(
            WithField(
                "steps",
                JsonNode.Parse(
                    """
                    [
                      {"label":"Open the list","screenshotFilename":"01-list.png"},
                      {"label":"Enter the details","screenshotFilename":"02-details.png"},
                      {"label":"","screenshotFilename":"03-submit.png"}
                    ]
                    """)),
            "Field \"steps[2].label\" must be a non-empty string");
    }
}
