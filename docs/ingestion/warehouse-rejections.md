# Warehouse rejection evidence

The opt-in consumer writes a restricted PostgreSQL rejection receipt keyed by stream and entry ID. Only a SHA-256 fingerprint of the payload, a bounded reason code and timestamp are stored. No raw malformed message or business record is copied to this table.

Malformed envelopes and invalid known typed projections are acknowledged only after evidence commits. Recovery of these terminal entries requires replay from the authoritative producer. Conflicting identities and unknown/future contracts remain pending for operator review; temporary database or Redis failures remain retryable. Identical receipt retries are idempotent; mismatched receipts are not acknowledged.

No API, permission grant, production activation, automatic replay, or stream retention policy is introduced. End-to-end Redis/PostgreSQL ACK behavior and operational review/replay still require staging acceptance. The consumer remains disabled by default.

CI includes an isolated real Redis/PostgreSQL worker acceptance test for abandoned pending recovery, duplicate delivery, malformed ACK, conflicting identity and future contract retention. CI success and staging acceptance must still be verified.
