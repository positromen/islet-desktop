# Security policy

## Reporting a vulnerability
Please don't open a public issue for security problems. Report them privately through
[GitHub's private vulnerability reporting](https://github.com/positromen/islet-desktop/security/advisories/new).

Include what you found, how to reproduce it, and what an attacker could do with it. You'll get a reply within a
week, and a fix or a plan within 30 days for confirmed issues. Credit is given in the release notes unless you'd
rather stay anonymous.

## In scope
- The phone link: anyone off your Wi-Fi reaching it, getting past the PIN, or writing files outside the received folder.
- Clipboard history readable without the Windows user's key, or private copies (password managers) being saved.
- Secrets (calendar feed addresses, keys) leaving Credential Manager or appearing in logs, backups or error reports.
- Claude Code hooks: `isletctl` being made to run something other than reporting events and decisions.
- Any network request a feature makes while its switch is off.

## Supported versions
Only the latest release receives security fixes.
