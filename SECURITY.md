# Security policy

RAM Reclaim requests administrator access and can affect running work. Incorrect targeting, unintended elevation, an action applied without the expected review, or unintended disclosure of inventory data should be treated as security concerns.

## Report privately

Use **Security → Report a vulnerability** in the [official repository](https://github.com/Sarakael78/ram-reclaim/security/advisories/new). Please do not post details in public issues, pull requests or comments.

If GitHub does not offer that button, [contact the maintainer](https://github.com/Sarakael78) with a request for a private channel. If no private route is listed, open a [channel request](https://github.com/Sarakael78/ram-reclaim/issues/new?template=question.yml) with **only** “Please enable private vulnerability reporting” in the question field. Wait for a private channel before sending any details.

Include the affected version or commit, Windows version, expected and observed behavior, impact, and minimal steps using fictional names or a disposable environment. Never send credentials, raw inventory archives, personal knowledge files or unredacted paths. Do not interrupt other people’s work to reproduce an issue.

## Supported versions

Fixes target the latest release and current development code. Older builds have no separate maintenance branch. If there is no release yet, identify the exact source revision. The maintainer will assess reports privately, request clarification if necessary and coordinate disclosure with the reporter. This is a volunteer project without a guaranteed response time.

## Running the app

Only run a build you trust. Keep the executable and matching scripts together somewhere other users cannot modify them. Check [download integrity](SUPPORT.md#verify-a-download), review targets and dependencies, and save work before acting. If a target or its state looks wrong, cancel and refresh.
