# Notification destinations

Pulse 1.0.0 includes general HTTP delivery and a custom sink contract. Telegram, Discord, Slack, Teams, and SMTP require provider-specific message formatting, credentials and throttling. A dedicated notification package is outside this release.

An application may register its own notification adapter with a destination threshold of Error or Critical. Apply rate limiting and deduplication in that adapter before transmitting. Store credentials in application settings outside the logs. [Custom sinks](custom-sinks.md) · [Remote delivery](remote-logging.md)
