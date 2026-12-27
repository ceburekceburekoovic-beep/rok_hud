# Crash-recovery test matrix

This is the implementation checklist for the future journal/recovery runtime. These are not claimed as passing tests yet.

- [ ] Crash after journal prepare, before flush.
- [ ] Crash after durable journal flush, before provider apply.
- [ ] Crash during provider apply.
- [ ] Crash after apply, before verification.
- [ ] Crash after verification, before result flush.
- [ ] Crash after result flush, before commit.
- [ ] Recovery inspects actual resource state instead of trusting the recorded phase.
- [ ] State equals expected state: complete or compensate according to policy.
- [ ] State equals before state: treat as not applied/already restored.
- [ ] Third-party state: record Conflict and do not overwrite automatically.
- [ ] Simulated power loss/buffer loss validates file and directory durability assumptions.
- [ ] Compensation is attempted only when a verified compensation procedure exists.
