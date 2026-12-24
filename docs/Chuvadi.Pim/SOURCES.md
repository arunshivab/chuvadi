# Chuvadi.Pim: clean-room sources

Implemented from published specifications only (D-427). No other implementation's source code was read.

- **vCard:**
  - RFC 6350 (vCard 4.0), RFC 2426 (3.0), RFC 2425 (directory profile);
  - the versit vCard 2.1 specification (1996);
  - RFC 6868 (parameter value encoding), RFC 6474 and RFC 6715 (extra properties, listed for writer notes).
- **iCalendar:**
  - RFC 5545; RFC 5546 (iTIP: METHOD, the REQUEST, REPLY and CANCEL rules of §3.2, the ordering of §2.1.5, and the
    REPLY written); RFC 6047 (iMIP, the MIME part the app writes); RFC 7986 (new properties); RFC 7529 (RSCALE:
    recognised, not expanded, except GREGORIAN; SKIP from §4.1, its processing order and the §4.3.4 leap-day example,
    in 0.2.0);
  - RFC 2445 for the old EXRULE;
  - Microsoft's published Open Specification [MS-OXCICAL] for Outlook's iCalendar forms (X-MICROSOFT properties,
    Windows zone names, X-ALT-DESC).
- **Encodings:**
  - RFC 2045 (quoted-printable, base64), RFC 4648, RFC 2397 (data: URI), RFC 3629 (UTF-8);
  - the WHATWG Encoding Standard labels, through the shared detector (owner: the Markup chat).
- **Time zones:**
  - RFC 5545 §3.6.5 (VTIMEZONE) and §3.3.5 (gaps and repeated times);
  - the OS database through .NET's `TimeZoneInfo` (BCL). No mapping table is embedded.

**Test oracle (test-only, D-163/D-164).** python-dateutil 2.9.0.post0 is run as a black box by
`tests/Chuvadi.Pim.Tests/Oracle/generate_rrule_oracle.py` to pin the expected instances of 1,600 rules:
- 41 rules are shaped after RFC 5545 §3.8.5.3;
- the rest are random.

Its source was not read. Where it differs from the RFC, the RFC wins (INTEROP.md).
