# Security test matrix

This is the implementation checklist for Broker and provider security. These are not claimed as passing tests yet.

- [ ] Broker derives caller identity from the authenticated OS/IPC context, never a request field.
- [ ] Every request enforces caller, session token, nonce, provider, operation, and resource scope.
- [ ] Replay attempts are rejected.
- [ ] Unknown provider IDs and operation codes are rejected.
- [ ] Provider capability boundaries prevent cross-domain operations.
- [ ] No UI, manifest, or extension input can supply arbitrary command strings.
- [ ] Quarantined components cannot receive new apply operations.
- [ ] Signature, hash, contract, and supported-build checks run before activation.
- [ ] Recovery paths enforce the same Broker capability policy.
- [ ] Offline profile targeting verifies SID → ProfileList → profile → NTUSER.DAT.
