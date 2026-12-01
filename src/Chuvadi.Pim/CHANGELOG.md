# Changelog: Chuvadi.Pim

## 0.1.0 (2026-12-01)

First release (D-427, D-428).

**vCard** (`Chuvadi.Pim.Contacts`)
- **Reader.** `VCardReader.Read` reads byte, stream and string input. It handles vCard 2.1, 3.0 and 4.0, and the forms
  real exports use:
  - CHARSET and QUOTED-PRINTABLE in "3.0" files;
  - bare 2.1 parameters;
  - multi-line base64 photos;
  - Apple groups;
  - `\:` in URLs;
  - a nested 2.1 AGENT. A nested card with no empty property before it becomes a top-level card, with a warning
    (D-431).
- **Model.** Every property is kept as written. Typed views cover the name, emails, phones, addresses, organisation,
  partial dates, photos and more. The lenient reader reports warnings with line numbers, and `Strict` turns them into
  exceptions.
- **Writer.** `VCardWriter` writes 3.0 (the default) or 4.0: UTF-8, CRLF, folded at 75 octets. RFC 6350's mappings are
  applied between versions, and every change is listed in `ConversionNotes`. It never blanks, skips or drops data
  (D-431): a malformed property, a character 3.0 cannot carry, a nested card deeper than `MaxNestingDepth` (4) or in a
  loop, or a nested card next to a value throws `PimWriteException`, naming the card, property, line, depth or
  character, and nothing is written.
- **Names** of properties, parameters and components are kept exactly as written; lookups ignore case and surrounding
  spaces (D-431).

**iCalendar** (`Chuvadi.Pim.Calendars`; a VCALENDAR is a `CalendarObject`, RFC 5545's "iCalendar object", D-431)
- **Reader.** `CalendarReader.Read` keeps every component and property. It understands:
  - METHOD (RFC 5546);
  - organizer and attendees;
  - alarms, which are only shown;
  - attachments, which are never fetched;
  - RFC 7986 properties;
  - Outlook's HTML description;
  - vCalendar 1.0 forms.
- **Time zones.** `CalendarTimeResolver` uses the file's VTIMEZONE first, with RFC 5545 gap and overlap rules. It then
  tries the OS time-zone database (`UseSystemTimeZones`, on by default, D-427 Q12). Otherwise the time is
  "unresolved" and shown as written.
- **Repetition.** Full RFC 5545 rules with RDATE, EXDATE, EXRULE and RECURRENCE-ID overrides. `Expand` is bounded
  (`MaxOccurrences` 1,000, a 1,000,000-step work budget) and says when it stopped. `ToDisplayText()` gives plain
  English. RSCALE rules are kept but not expanded.

**Scheduling** (iTIP, RFC 5546; D-435, D-436)
- **Reading.** `SchedulingMessage.From` describes a REQUEST, CANCEL or REPLY: one `SchedulingItem` per VEVENT/VTODO
  with UID, SEQUENCE (and as written), RECURRENCE-ID, RANGE and DTSTAMP; for a REPLY, each attendee's answer with an
  English `ToDisplayText()`; for a CANCEL, whether it cancels the whole series and whom it names. RFC 5546 §3.2
  problems are warnings. `SchedulingItem.Compare` orders versions by SEQUENCE, then DTSTAMP (§2.1.5).
- **Writing a REPLY.** `CalendarReplyWriter.Write` answers ACCEPTED, TENTATIVE or DECLINED for one attendee:
  - UID, SEQUENCE, RECURRENCE-ID, ORGANIZER, DTSTART, DTEND/DURATION, SUMMARY, CALSCALE and the VTIMEZONEs they use
    are echoed exactly as received;
  - on the replier's ATTENDEE line only PARTSTAT changes;
  - DTSTAMP is the reply time;
  - an optional COMMENT carries the note.
  - A replier not on the list gets an added ATTENDEE line, with a note.
  - One occurrence with no changed copy gets a RECURRENCE-ID computed from the event's own rule, in DTSTART's form,
    and checked to be a real occurrence. Its DTSTART and DTEND are written too, in the invite's own form, the
    invite's DTEND being the series start plus the series' length; a DURATION line is echoed as received (D-438:
    Outlook refuses such a reply without DTSTART, "Invalid ICAL element: DTSTART").
  - It refuses (with `PimWriteException`) rather than make up anything it must echo. New `PimWriteProblem` values:
    NotARequest, MissingUid, MissingOrganizer, NotICalendar20, NotAnOccurrence, OccurrenceBeyondLimit.
  - New `PimWarningCode` values: SchedulingProblem, AttendeeAdded, AttendeeMatchedTwice, TimeZoneNotInRequest,
    OverrideUsed, DuplicateProperty.

**Common**
- **Encodings** go through the shared encoding detector (D-427 §5): BOM, then the caller's encoding, then UTF-8 by
  specification, then the UTF-8 check, then Windows-1252. CHARSET values use the WHATWG labels. Invalid bytes become
  U+FFFD and are counted.
- **Limits** are on by default, and `ForTrustedInput()` turns them off. Errors are `PimFormatException` (an
  `IOException`) and `PimLimitExceededException`; nothing else is thrown, which is mutation-fuzz tested.
- **No recursion** on input structure. No network, no disk; only the OS time-zone database is read, and that can be
  switched off.
