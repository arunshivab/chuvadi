# Chuvadi.Structured: real reports

| Seen in | What the report does | What the reader does |
|---|---|---|
| Large mailbox providers | DMARC as `.zip` holding one `.xml`, or `.xml.gz` | both recognised by their first bytes |
| Newer reporters | the `urn:ietf:params:xml:ns:dmarc-2.0` namespace, `np`, `testing`, `discovery_method`, `generator` | elements matched by local name; the extra fields are in the model |
| Some reporters | trailing spaces in values, mixed case in domains | kept exactly as written |
| TLS-RPT senders | `mx-host` as one string instead of a list | read as a list of one |

To be confirmed on real reports from Arun's domains with `samples/Chuvadi.Structured.ManualTests -- <folder>`.
