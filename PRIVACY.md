# Privacy

Sodalis runs locally and reads Outer Wilds state through its read-only OWML
telemetry mod. It does not modify game saves. Each Outer Wilds profile receives
an opaque local key and isolated data beneath
`%LOCALAPPDATA%\Sodalis\profiles`.

Voice and image turns use the player's own signed-in ChatGPT/Codex account.
Sodalis requires no OpenAI API key. Microphone audio is not stored. Screenshots
are captured only for an utterance containing the exact word `investigate`,
kept in bounded local buffers, and supplied to Codex for that turn.

Uninstall and upgrade preserve expedition data by default. The tray's reset
action affects only the current profile's Sodalis data, keeps a timestamped
backup, and never changes the Outer Wilds save.
