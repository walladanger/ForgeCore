# Safety and Validation Requirements

## Configuration transaction

Every setting change must follow:

1. Preflight
2. Capability check
3. Backup
4. Apply
5. Restart minimum required component
6. Read effective value
7. Health check
8. Smoke inference
9. Compare requested and effective values
10. Commit or rollback
11. Audit log

## Early-phase exclusions

Do not write:

- GPU voltage
- GPU clocks
- fan curves
- BIOS
- firmware
- driver configuration
- CPU voltage
- memory timings
- operating-system security controls

## Data safety

- Preserve model files.
- Preserve logs.
- Preserve user profiles.
- Do not remove provider data by default.
- Preview support bundles.
- Redact secrets.
- Store credentials in OS credential storage.

## Metric integrity

Every metric must carry:

- name
- units
- timestamp
- source
- confidence
- actual/reported/inferred/estimated classification
- device identity
- session identity where relevant
