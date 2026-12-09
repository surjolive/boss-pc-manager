# Security policy

BOSS PC MANAGER is a Windows utility, not antivirus software. Windows Defender and Windows Firewall remain authoritative.

## Reporting a vulnerability

Please do not publish exploit details or sensitive logs in a public issue. Use GitHub's private vulnerability reporting for this repository when available. If it is unavailable, contact the maintainer through the SURJO LIVE GitHub profile and include a concise impact description, affected version, and safe reproduction details.

Reports are reviewed as time permits. Do not include real personal documents, credentials, or unredacted machine identifiers in a report.

## Security design

- The app runs without elevation by default; repair commands request UAC separately.
- Cleaner operations preview allowlisted paths and require confirmation.
- Process termination excludes protected names and session-zero processes and requires confirmation.
- Startup registry changes are current-user only, confirmed, and backed up for restoration.
- The app does not disable Windows Security or claim antivirus protection.