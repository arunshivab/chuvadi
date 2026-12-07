# Chuvadi.Pim: what real files do (vendor quirks)

Status 0.1.0. Built from the published specifications. The vendor behaviours below are handled from what is commonly
written and documented. **They are still to be confirmed on real exports from Arun's machine** (the sample-file step).
Results will be added here.

## vCard

| Seen in | What the file does | What the reader does |
|---|---|---|
| Phones (Android) | 2.1 with `CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE`, soft line breaks (`=` at line end, no leading space) | QP decoded with soft breaks, then the charset applied |
| Phones, old Outlook | 2.1 bare parameters `TEL;CELL;PREF:` | read as TYPE values (`IsBare`) |
| Phones | 2.1 base64 photo over several lines, ended by a blank line, with or without indentation | joined until a non-base64 or blank line |
| Outlook classic | "3.0" files with 2.1 forms (CHARSET, QUOTED-PRINTABLE) and ANSI text | same handling as 2.1; non-UTF-8 bytes fall back to Windows-1252 |
| Apple | groups `item1.EMAIL` + `item1.X-ABLabel` | `Group` kept; X-ABLabel kept |
| Google | `\:` in URL values | read as `:` (`RawValue` and `EscapedValue` keep `\:`) |
| Many | `CHARSET=ISO-8859-1` with € and smart quotes | WHATWG: read as windows-1252 |
| Japanese 2.1 | Shift_JIS text whose trail byte is 0x5C (`\`) | decoded before unescaping, so not taken as an escape |
| 4.0 | RFC 6868 `^n ^' ^^` in parameters | decoded in 4.0 only (2.1/3.0 keep `^`) |
| Broken 2.1 exports | a nested `BEGIN:VCARD` that does not follow an empty `AGENT:` | read as a top-level card after its outer card, with a warning naming both (D-431) |
| Hand-edited files | spaces around names (`TEL ;TYPE=work`) | names kept as written; lookups ignore the spaces |

**Writer:**
- **Classic Outlook** is known to import only the first card of a multi-card file. To check on Arun's machine; an
  app can write one file per contact.
- **3.0 without a BOM:** whether classic Outlook reads it as UTF-8 is to be checked. `WriteByteOrderMark` exists for
  that.
- **4.0 cards written as 3.0:** a parameter value with a double quote or a line break (for example a 4.0 ADR `LABEL`
  with two lines) cannot be written in 3.0. The writer throws `PimWriteException` (`CharacterNotWritable`) rather
  than change it; write 4.0 for such cards.

## iCalendar

| Seen in | What the file does | What the reader does |
|---|---|---|
| Outlook / Exchange | Windows zone names as TZID, a VTIMEZONE with 1601 onsets | the VTIMEZONE is evaluated (rules from 1601); the name is never needed |
| Outlook | `X-ALT-DESC;FMTTYPE=text/html` | `HtmlDescription` (raw; sanitize it before showing) |
| Outlook | exceptions as separate VEVENTs with `RECURRENCE-ID` | linked as `Overrides` and applied by `Expand` |
| Google | IANA TZID with a VTIMEZONE; `CONFERENCE`; all-day `VALUE=DATE` | handled |
| Thunderbird | `TZID=/mozilla.org/…/Area/City` | when no VTIMEZONE: the trailing `Area/City` tried with the OS |
| Some generators | TZID with no VTIMEZONE at all | the OS database (if allowed), else `Unresolved` |
| Old phones | vCalendar 1.0 with QP and non-UTF-8 text | QP handled; the UTF-8 rule is not applied to VERSION:1.0 |
| Some generators | a bare VEVENT with no VCALENDAR around it | read into a calendar of its own, with a warning |

**Scheduling (iTIP).** The REPLY echoes the received lines exactly, so whatever a vendor put on them goes back unchanged:
Outlook's quoted CNs and upper-case `MAILTO:`, Google's `X-NUM-GUESTS`, and Exchange's Windows zone names with their
VTIMEZONE. Nothing in the reply is tailored to a vendor. Arun's sample invites (Outlook, Google, Apple, Android, Teams,
Zoom) are the check: the manual program writes a REPLY for each, and it is imported back into the organiser's client
by eye. What those checks find is recorded here.

Cases the writer is tested for (from the specifications; to be confirmed against the sample files):

| Case | What the reply writer does |
|---|---|
| the organiser is also listed as an ATTENDEE | only the replier's line is written |
| a changed occurrence as its own VEVENT with RECURRENCE-ID (the Outlook form above) | replying to it echoes that RECURRENCE-ID and its SEQUENCE |
| a TZID with no VTIMEZONE | echoed; no VTIMEZONE made up; a note |
| the replier is not listed (invited through a group, or forwarded) | an ATTENDEE line is added for the replier, with a note (RFC 5546) |

**Checked live against Outlook (outlook.com, new Outlook, 30 Nov – 1 Dec 2026, Arun's own accounts).** A weekly series of
6 occurrences was sent to Gmail, with one occurrence moved. The REPLYs were written by this library and sent as
`text/calendar; method=REPLY` (iMIP). Outlook's tracking panel showed each answer on the right occurrence:
- an accept for the whole series;
- a tentative for the moved occurrence (its RECURRENCE-ID and SEQUENCE echoed);
- a decline for one unchanged occurrence (RECURRENCE-ID computed from the rule).

A reply to one unchanged occurrence **without DTSTART is refused by Outlook** ("Invalid ICAL element: DTSTART"; it shows
the mail with the calendar part as an attachment), although RFC 5546 makes DTSTART optional in a REPLY. Since D-438 the
writer always writes DTSTART and DTEND for such an occurrence. If a server is ever found that rejects them, a setting is
the planned follow-up.

**Recurrence: where an implementation differs from RFC 5545.** With FREQ=WEEKLY and BYSETPOS, RFC 5545 §3.3.10 applies
BYSETPOS to the whole week (from WKST) that holds DTSTART. python-dateutil, our test oracle, counts the first week from
DTSTART. Pim follows the RFC. 3 of the 1,600 oracle rules show the difference, and they are pinned in the tests.
