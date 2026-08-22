# Closing the Loop

**Audience:** Reviewers

---

## Overview

How to close out an incident review.

## Steps

### Step 1: Submit the report

![Submit the report](./_images/closing-the-loop/01-submit.png)

```clio-notification
{"channel":"email","templateId":"incident-report-new","subject":"A new incident report was submitted","recipientRole":"the review team","ref":"01-1-email-incident-report-new.json"}
```

```clio-notification
{"channel":"sms","recipientRole":"the on-call reviewer","ref":"01-2-sms.json"}
```

### Step 2: Assign the follow-up task

![Assign the follow-up task](./_images/closing-the-loop/02-assign.png)

```clio-notification
{"channel":"slack","recipientRole":"the quality | safety channel","ref":"02-1-slack.json"}
```

## Notifications

This workflow sends the following notifications automatically. Recipients are shown as roles; each message is shown at the step that triggers it.

| Step | Channel | Message | Recipient |
| --- | --- | --- | --- |
| 1 | Email | A new incident report was submitted | the review team |
| 1 | Text message | Text message | the on-call reviewer |
| 2 | Slack | Slack message | the quality \| safety channel |
