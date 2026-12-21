# n8n setup

For the hosted instance `https://restaurant-n8n-5i1u.onrender.com`. Deploy the API first ([steps](render-deployment.md)): the new workflow 06 needs the new API, and the new API refuses the old one.

## 1. Credentials

| Name | Type | Header | Value |
| --- | --- | --- | --- |
| Restaurant development webhook | Header Auth | `X-Restaurant-Webhook-Token` | existing |
| Restaurant Groq API | Bearer Auth | | existing Groq key |
| Restaurant Meta Bridge | Header Auth | `X-Restaurant-Meta-Bridge-Token` | same as `Automation__MetaBridgeToken` |
| Restaurant Meta Test API | Bearer Auth | | Meta test access token |
| **Restaurant API service** (new) | Header Auth | `X-Restaurant-Service-Token` | same as `Automation__SharedSecret` |

The workflow files contain the API and n8n addresses as plain text. If yours differ from `restaurant-api-test.onrender.com` and `restaurant-n8n-5i1u.onrender.com`, change them in the HTTP nodes.

## 2. Replace 06 and 03, add 07 to 10

Two published workflows cannot share a webhook path, so for **06** and then **03**: unpublish the old copy and rename it "old", import the new file, then select the credential in every node that shows a warning. Leave 01 and 02 alone.

Fill in the placeholders:

| Placeholder | Where | Value |
| --- | --- | --- |
| `REPLACE_WITH_GRAPH_VERSION` | 03, 07, 08, 10 | the version shown in Meta's API Setup page |
| `REPLACE_WITH_TEST_PHONE_NUMBER_ID` | 03, 07, 08, 10 | Meta test number id |
| `REPLACE_WITH_ALLOWLISTED_RECIPIENT` | 03, 07 | your test customer number, digits only |
| `REPLACE_WITH_ALLOWLISTED_STAFF_RECIPIENT` | 08, 10 | your staff test number, digits only |

Publish in this order: 06, 03, 07, 08, 09, 10. Delete the old copies after a successful test.

## 3. Test

Send "menu" from the allowlisted phone. Wake both services first by opening `/health/ready` on the API and `/healthz` on n8n.

| Symptom | Check |
| --- | --- |
| no reply | dashboard → Failed events; API logs for `Meta` |
| `backend_unavailable` from 06 | is the API awake; does the API service credential match `Automation__SharedSecret` |
| 404 from a webhook | the workflow is not published |
| `meta_token_expired` | temporary Meta tokens last about a day; update the n8n credential and `Meta__AccessToken` |
| "Our assistant is busy" | Groq failed or is rate limited; keywords still work |
| assistant stays silent | a person has the chat: hand it back under Waiting for staff |
