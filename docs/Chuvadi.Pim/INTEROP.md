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

**Folding in vCard 2.1 (0.2.0, D-511).** vCard 2.1 folds "using the RFC 822 folding technique" (§2.1.3), and RFC 822
unfolds by keeping the whitespace, so a folded 2.1 value keeps its space; 3.0 (RFC 2425) and 4.0 (RFC 6350) remove it.
A quoted-printable value that ends a line in "=" and continues on an indented line is read in a 2.1 card as RFC 2045
says (the soft break goes, the space stays: "Ward=" / " 41" is "Ward 41"). In a 3.0 or 4.0 card the version's
unfolding applies and the reader warns `QuotedPrintableFolded`. A producer that folded a 2.1 file the RFC 2425 way (an
added space) would now show that space; none is known, and the Auditor's probes and the sample files fold at a space.
Where the kept space looks added (next to other whitespace, or starting the value), the reader warns
`FoldWhitespaceKept` and keeps the value as read (D-514).

## iCalendar

| Seen in | What the file does | What the reader does |
|---|---|---|
| Outlook / Exchange | Windows zone names as TZID, a VTIMEZONE with 1601 onsets | the VTIMEZONE is evaluated (rules from 1601); the name is never needed |
| Outlook | `X-ALT-DESC;FMTTYPE=text/html` | `HtmlDescription` (raw; sanitize it before showing) |
| Outlook | exceptions as separate VEVENTs with `RECURRENCE-ID` | linked as `Overrides` and applied by `Expand` |
| Google | IANA TZID with a VTIMEZONE; `CONFERENCE`; all-day `VALUE=DATE` | handled |
| Thunderbird | `TZID=/mozilla.org/…/Area/City` | when no VTIMEZONE: the trailing `Area/City` tried with the OS |
| Some generators | TZID with no VTIMEZONE at all | the OS database (if allowed), else `Unresolved` |
| Old phones | vCalendar 1.0 with QP and non-UTF-8 text | QP handled; the UTF-8 rule is not applied to VERSION:1.0; folds keep their whitespace (RFC 822) and a QP soft break before a folded line reads as RFC 2045 says (0.2.0, D-516) |
| Some generators | a bare VEVENT with no VCALENDAR around it | read into a calendar of its own, with a warning |
| Outlook, Google | `WKST=SU` on weekly rules | used for the dates; from 0.2.0 the display text says "weeks start on Sunday" |
| Some servers | `RDATE;VALUE=PERIOD` for extra sessions of a different length | from 0.2.0 each such occurrence ends at its period's end |
| Some generators | x-names inside RRULE (`X-…=…`), or SKIP without RSCALE | kept in the rule text, not used for the dates, warned (`RecurrencePartIgnored`) |
| Some generators | the same RECURRENCE-ID on two overrides | the later one is used, warned (`DuplicateOverride`) |
| Some servers | `RECURRENCE-ID;RANGE=THISANDFUTURE` | applied to that occurrence only, warned in `Expand` (`RangeNotApplied`) |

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

**Organiser messages (0.3.0).** Written to the RFC only; nothing is tailored to a vendor. Choices made with common
clients in mind, all within RFC 5546:
- a CANCEL of one occurrence carries that occurrence's DTSTART and DTEND as well as RECURRENCE-ID (some clients need
  them to find the occurrence);
- addresses are written as `mailto:` URIs; CN and other parameters are quoted only when they hold `:`, `;` or `,`, and
  use RFC 6868 caret encoding for quotes and line breaks;
- every TZID has a VTIMEZONE in the message, so a client never needs to know the zone name.

To be checked against Arun's clients by eye (not yet done): a REQUEST, an update, a moved occurrence, a cancelled
occurrence, a THISANDFUTURE cancel and a DECLINECOUNTER, each sent as iMIP and opened in the receiving client. What
those checks find is recorded here.

**Time zones that .NET reads a day out (D-566 P-6).** Some zone files give a rule time of 24:00 or later, or below
00:00: Africa/Cairo, Asia/Jerusalem (Asia/Tel_Aviv), America/Nuuk (America/Scoresbysund) and America/Santiago today.
.NET on Linux reads such a rule a day out for the years after its last listed change (2037), so the writer cannot
build a correct VTIMEZONE from it, and refuses with `TimeZoneNotWritable`, naming the zone. An app that needs one of
these zones gives its own VTIMEZONE in `CalendarInvite.TimeZoneDefinitions`. The check compares the system's rule
with its own listed changes, so it starts and stops refusing by itself as the system's data changes.

