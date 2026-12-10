# CreditInsight Categorizer

Java 25 Spring Boot gRPC service. The shared contract is in `../proto/creditinsight/categorization/v1/categorization.proto`. The service assigns CreditInsight merchant labels and returns the original MCC and matching Visa entry. The Analyser owns transaction categories, budget roles, rules and flags.

Run `./mvnw clean verify` with JDK 25 to generate the contract and run the lookup and gRPC tests. Run `./mvnw spring-boot:run` to start the service on port 9091. On Windows use `mvnw.cmd`.

Aspire starts this service alongside the Analyser. With grpcurl installed, check its health using `grpcurl -plaintext localhost:9091 grpc.health.v1.Health/Check`.

## MCC lookup

The service joins [the Visa catalogue](src/main/resources/visa-mcc-catalog.json) and [the reviewed merchant labels](src/main/resources/mcc-merchant-labels.json) at startup in one read-only `HashMap`. It performs one in-memory lookup per supplied MCC, with expected O(1) cost per lookup and O(n) work for a batch of n descriptors.

1. Echo the descriptor ID and original MCC, preserving field presence. An exact match returns Visa's code, title, physical PDF page and edition with source `MCC`. Missing, blank, malformed and unlisted codes have source `UNKNOWN` and an absent Visa match.
2. Return the reviewed merchant label with `merchant_label_source` set to `MCC`. Where the mapping has no label, return `MERCHANT_LABEL_UNKNOWN` and label source `UNKNOWN`. For example, `6012` has an exact Visa entry and an unknown merchant label.
3. Use the same merchant labels for the planned AI fallback on eligible descriptors whose caller omitted the MCC. The fallback will record AI as the label source. [CRED-38](https://keyhole.atlassian.net/browse/CRED-38)

The reviewed set covers grocery retailers, food service, motor fuel, EV charging, utilities, gambling operators, debt collection agencies, airlines, lodging and auto rentals. It lists exact codes, including the individual airline, lodging and rental merchants in the three Visa travel tables.

The Analyser integration will resolve the merchant label and transaction context into a final category before rules run. For example, `7995` yields `GAMBLING_OPERATOR`. The Analyser decides whether the transaction represents a stake, winnings or unresolved activity. [CreditInsight taxonomy v2](https://keyhole.atlassian.net/wiki/spaces/Trainees/pages/1102643209) · [CRED-36](https://keyhole.atlassian.net/browse/CRED-36)

## Catalogue provenance

The catalogue contains all 938 code and title rows from Section 2 of the October 2026 manual, including merchant-specific travel codes. It records the source PDF's SHA-256. Page numbers count the cover as page one. [Pinned Visa manual in Confluence](https://keyhole.atlassian.net/wiki/spaces/Trainees/pages/1123352577)

Regenerate the catalogue from this module with Python 3 and `pdfplumber` 0.11.9.

```sh
python3 tools/extract_visa_mcc_catalog.py /path/to/visa-merchant-data-standards-manual.pdf \
  > /tmp/visa-mcc-catalog.json
diff -u src/main/resources/visa-mcc-catalog.json /tmp/visa-mcc-catalog.json
```
