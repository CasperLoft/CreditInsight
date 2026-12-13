# CreditInsight Counterparties

Java 25 Spring Boot gRPC service. The shared contract is in `../proto/creditinsight/counterparties/v1/counterparties.proto`. The service assigns CreditInsight merchant labels and returns the original MCC and matching Visa entry. The Analyser owns transaction categories, budget roles, rules and flags.

Run `./mvnw clean verify` with JDK 25 to generate the contract and run the lookup and gRPC tests. Run `./mvnw spring-boot:run` to start the service on port 9091. On Windows use `mvnw.cmd`.

Aspire starts this service alongside the Analyser. With grpcurl installed, check its health using `grpcurl -plaintext localhost:9091 grpc.health.v1.Health/Check`.

## MCC lookup

The service joins [the Visa catalogue](src/main/resources/visa-mcc-catalog.json) and [the reviewed merchant labels](src/main/resources/mcc-merchant-labels.json) at startup in one read-only `HashMap`. It performs one in-memory lookup per supplied MCC, with expected O(1) cost per lookup and O(n) work for a batch of n descriptors.

1. Echo the descriptor ID and original MCC, preserving field presence. An exact match returns Visa's code, title, physical PDF page and edition with source `MCC`. Missing, blank, malformed and unlisted codes have source `UNKNOWN` and an absent Visa match.
2. Return the reviewed merchant label with `merchant_label_source` set to `MCC`. Where the mapping has no label, return `MERCHANT_LABEL_UNKNOWN` and label source `UNKNOWN`. For example, `6012` has an exact Visa entry and an unknown merchant label.
3. Use the same merchant labels for the AI fallback on eligible descriptors with an omitted or unmapped valid MCC. The fallback records AI as the label source. [CRED-38](https://keyhole.atlassian.net/browse/CRED-38)

The reviewed set covers grocery retailers, food service, motor fuel, EV charging, utilities, gambling operators, debt collection agencies, cash disbursements (ATMs and bank counters, `6010` and `6011`), airlines, lodging and auto rentals. It lists exact codes, including the individual airline, lodging and rental merchants in the three Visa travel tables.

The Analyser resolves the merchant label and transaction context into a final category before rules run. For example, `7995` yields `GAMBLING_OPERATOR`. The Analyser decides whether the transaction represents a stake, winnings or unresolved activity. [CreditInsight taxonomy v2](https://keyhole.atlassian.net/wiki/spaces/Trainees/pages/1102643209) · [CRED-36](https://keyhole.atlassian.net/browse/CRED-36)

## Catalogue provenance

The catalogue contains all 938 code and title rows from Section 2 of the October 2026 manual, including merchant-specific travel codes. It records the source PDF's SHA-256. Page numbers count the cover as page one. [Pinned Visa manual in Confluence](https://keyhole.atlassian.net/wiki/spaces/Trainees/pages/1123352577)

Regenerate the catalogue from this module with Python 3 and `pdfplumber` 0.11.9.

```sh
python3 tools/extract_visa_mcc_catalog.py /path/to/visa-merchant-data-standards-manual.pdf \
  > /tmp/visa-mcc-catalog.json
diff -u src/main/resources/visa-mcc-catalog.json /tmp/visa-mcc-catalog.json
```

## AI fallback

When `ai_fallback_enabled` is true, the service can send sanitized merchant text to Claude for descriptors with an omitted MCC or a valid MCC without a merchant label. When it is false, unknown labels do not mark the batch incomplete. Set `ANTHROPIC_API_KEY`, `COUNTERPARTIES_AI_MODEL` (a model supporting structured outputs), and optionally `COUNTERPARTIES_AI_TIMEOUT` (ISO-8601 duration, default `PT10S`) externally. When fallback is enabled and eligible items need an AI call, missing credentials or model leave those items unknown and the batch incomplete. No SDK or application retry is used. The call budget is capped by the gRPC deadline with 200 ms reserved for the response. The Analyser's Counterparties service deadline defaults to 12 seconds, while the API's analysis deadline defaults to 30 seconds; shorter upstream deadlines still take precedence.

The filter rejects URLs, email addresses and inputs longer than 256 characters, removes tokens containing digits, strips punctuation from remaining tokens, and normalizes case and whitespace. It is not a personal-data detector. Sanitization can remove meaningful merchant information and merge distinct names. Duplicate sanitized names are sent once, with descriptor associations retained locally. Requests are split into batches of at most eight names, with up to four provider calls running concurrently within the shared deadline. A failed batch leaves its names unknown without discarding successful batches. Claude echoes each sanitized name; duplicate, missing, or unexpected names invalidate that batch, and reordered results are matched by name. Claude receives the sanitized counterparty names and the closed label vocabulary, without transaction IDs, MCCs or amounts. Only a valid known label with a nonempty explanation and self-reported `high` confidence is accepted. This confidence is not calibrated; it is a prototype gate, not evidence of accuracy. Invalid, missing, refused or low-confidence results remain unknown and mark the batch incomplete; MCC results survive provider failures. `incomplete` describes unresolved eligible fallback items, including valid unmapped MCCs. Malformed supplied MCCs do not enter fallback. Automated credit decisions and production readiness are outside the current prototype.

For analyses, the Analyser sets `ai_fallback_enabled` on the Counterparties request only when its `COUNTERPARTIES_AI_ENABLED` setting and the analysis request's `ai_fallback_enabled` are both true. The .NET client sets the latter from `AnalysisService:AiFallbackEnabled`. The local Aspire AppHost enables both settings for the sandbox stack; standalone services default to disabled.

## Live synthetic evaluation

The AppHost forwards its `Parameters:anthropic-api-key` user secret to the Counterparties service when present. Configure `Parameters:counterparties-ai-model` separately, for example via `Parameters__counterparties-ai-model=claude-haiku-5-5` in the AppHost environment. Choose a model available to the work account that supports structured outputs. An unconfigured key or model leaves the fallback unavailable; the rest of the application can start. Do not commit credentials or paste them into logs.

### Developer setup

Each developer needs an authorized Anthropic API key obtained through the team's approved secret-sharing process; .NET user secrets are local to the developer's account and are not shared by Git. From the repository root, run the following command and enter the key at the hidden prompt (Python 3 and the .NET SDK are required):

```sh
python3 -c 'import getpass,json,subprocess; key=getpass.getpass("Anthropic API key: "); subprocess.run(["dotnet","user-secrets","set","--project","CreditInsight.AppHost/CreditInsight.AppHost.csproj"], input=json.dumps({"Parameters:anthropic-api-key":key}), text=True, check=True)'
```

Set an available model when starting Aspire. For example, from the repository root on macOS/Linux, run `env 'Parameters__counterparties-ai-model=claude-haiku-5-5' aspire run --apphost CreditInsight.AppHost/CreditInsight.AppHost.csproj`. In PowerShell, set `${env:Parameters__counterparties-ai-model} = "claude-haiku-5-5"` before starting Aspire. A model name is not a credential. The Aspire test stack enables AI fallback, and calls incur API charges. Remove the local key when no longer needed with `dotnet user-secrets remove --project CreditInsight.AppHost/CreditInsight.AppHost.csproj Parameters:anthropic-api-key`.

The test below makes two billable API requests. It uses only the synthetic fixtures in `src/test/resources/claude-evaluation-v1.json`. The model is passed explicitly; the API key is read from the AppHost user-secrets store into the child process environment, not printed or passed as a command argument. Run from this directory after setting the secret:

```sh
export COUNTERPARTIES_AI_MODEL=claude-haiku-5-5
python3 -c 'import json,os,pathlib,subprocess; p=pathlib.Path.home()/".microsoft/usersecrets/e1735576-40ce-4d2e-9e59-cfeea5940630/secrets.json"; d=json.loads(p.read_text(encoding="utf-8-sig")); e=os.environ.copy(); e["ANTHROPIC_API_KEY"]=d.get("Parameters:anthropic-api-key") or d.get("Parameters",{}).get("anthropic-api-key", ""); e["CREDITINSIGHT_CLAUDE_LIVE_EVAL"]="true"; raise SystemExit(subprocess.run(["./mvnw", "-Dtest=ClaudeLiveEvaluationTest", "test"],env=e).returncode)'
```

`target/claude-evaluation.json` contains expected and actual labels, sources, batch status, provider HTTP status and token counts when available, error types, model, dataset and prompt versions, and the first and subsequent call latencies. It deliberately omits keys, HTTP bodies and exception messages. The test allows a 60-second provider deadline to observe the live service; that does not change the application's default 10-second timeout. The current prompt version is `merchant-label-v2`. Increase the prompt version in `ClaudeMerchantLabelProvider` when changing its instructions.

### Recorded run: 11 December 2026

- `claude-haiku-5-5`, `merchant-label-v1`, `synthetic-merchants-v1`: two successful HTTP 200 requests. All seven fixture expectations matched in both runs, including an MCC lookup, a rejected URL and two descriptors deduplicated after sanitization. The ambiguous descriptor remained unknown. Both batches were incomplete, as expected for unresolved synthetic inputs.
- Expected → actual in each run: grocery and its duplicate `GROCERY_RETAILER` → `GROCERY_RETAILER`; fuel `MOTOR_FUEL_RETAILER` → `MOTOR_FUEL_RETAILER`; restaurant `FOOD_SERVICE` → `FOOD_SERVICE`; ambiguous and rejected inputs `UNKNOWN` → `UNKNOWN`; MCC `5411` `GROCERY_RETAILER` → `GROCERY_RETAILER`. The three merchant types were sourced from AI; the MCC was sourced from MCC lookup. No provider errors were recorded.
- First call: 3,578 ms, 822 input and 348 output tokens. Subsequent call: 2,095 ms, 822 input and 355 output tokens. This sample is too small to characterize latency; the first call exceeded the previous 3-second limit, so the prototype defaults were increased to 10 seconds for Claude and 12 seconds for the Counterparties service RPC.
- At the published Haiku 5.5 short-prompt rates of $0.10 per million input tokens and $0.50 per million output tokens, the two calls are estimated at $0.0005124 total, before account-specific pricing or other charges. [Anthropic pricing](https://platform.claude.com/docs/en/about-claude/pricing).
- This deliberately small, easy synthetic fixture is a connectivity and behavior check, not an accuracy estimate or production validation. A broader labelled evaluation, calibrated quality targets, privacy and retention assessment, and an appropriate end-to-end deadline remain open under [CRED-32](https://keyhole.atlassian.net/browse/CRED-32).
- An additional synthetic gRPC request on 11 December passed through the Aspire-launched Analyser and Counterparties service using the AppHost user secret and the configured model. It returned an AI-sourced grocery label with an explanation and an MCC-sourced grocery label in the same complete batch. This tested the Analyser gRPC boundary, not the .NET bank-data API.
