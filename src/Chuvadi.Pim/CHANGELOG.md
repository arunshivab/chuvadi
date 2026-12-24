# Changelog: Chuvadi.Pim

## 0.3.0 (2026-12-24)

Rule 5 approved by Arun (D-518: Q-A, Q-B, Q-C1, Q-C2 and Q-C3 as leaned; Q-E kept deferred). New public members
only; two behaviour changes, listed below.

**RFC 5546 methods.**
- `SchedulingMethod` gains `Publish`, `Add`, `Refresh`, `Counter` and `DeclineCounter`, after `Other`, so existing
  values keep their numbers.
- Each is checked against its RFC 5546 restriction table, §3.2 for VEVENT and §3.4 for VTODO, as
  `SchedulingProblem`s: what it must carry, and what it must not. A property or VALARM that must not be there is
  reported and kept as read. ADD needs a SEQUENCE above 0.
- This replaces 0.2.0's "not described" Problem for ADD, REFRESH, COUNTER and DECLINECOUNTER.
- **Changed:** PUBLISH now reads as `Publish` and is checked; 0.2.0 read it as `Other`, unchecked.
- New for COUNTER: `SchedulingItem.Proposal` (`SchedulingProposal`) holds the proposed start, end or duration,
  location and summary, the attendees and the comment. `Changes(held)` (`SchedulingChange`) lists what differs from
  the event the app holds, comparing values exactly as written. Nothing is applied.

**THISANDFUTURE.**
- **Changed:** an override with `RANGE=THISANDFUTURE` now moves every later instance (rule and RDATE, named by
  RECURRENCE-ID) by its wall-clock change of time, and gives each its length (RFC 5545 §3.8.4.4). A 09:00 meeting
  stays at 09:00 across a clock change.
  - An instance with its own override keeps it; EXDATEs still remove.
  - Where two ranges overlap, the later range start governs.
  - Instances moved across the window's edges are found.
- **New:** `CalendarOccurrence.Range` holds the range override; `Override` stays null.
- **REPLY:** a reply to a moved occurrence gives its moved DTSTART and DTEND, with RECURRENCE-ID unchanged. It echoes
  the range override's DURATION when it has one; otherwise it adds a note.
- `RangeNotApplied` is no longer raised by `Expand`. The enum value stays.

**Organiser side** (D-520; Rule 5 approved D-529: Q-F1 to Q-F8 as leaned). New public members only.
- `CalendarInvite` (with `InviteAddress`, `InviteAttendee`, `InviteAlarm`, `InviteConference`, `InviteProperty`,
  `InviteParameter`, `InviteComponent`): one meeting and its changed occurrences. `CalendarInvite.FromEvent` makes
  one from an event read in, carrying everything the model does not type exactly as read.
- `CalendarInviteWriter`: `Request`, `RequestOccurrence`, `Cancel`, `CancelOccurrence` (one occurrence, or
  THISANDFUTURE), `RemoveAttendees`, `DeclineCounter`. Returns `CalendarMessage` (text, UTF-8, MIME type, notes).
- `CalendarFileWriter`: `Write` (a plain .ics file) and `Publish`.
- `InviteChanges.Compare` (the changes that need a higher SEQUENCE, and the minimum) and `ResetAnswers`.
- Each message is read back and checked against RFC 5546's table for its METHOD before it is returned.
- Refused, never fixed: new `PimWriteProblem` values `RequiredPropertyMissing`, `PropertyNotAllowed`,
  `SequenceNotIncremented`, `TimeZoneNotWritable` and `InvalidValue` (added after the existing values).
- VTIMEZONEs are the app's own or built from the operating system's zone data, then compared with it over 30 years;
  a zone that does not match exactly is refused.
- Building blocks: `CalendarDateTime.Utc`, `Zoned`, `Floating`, `Date`; `CalendarDuration.Create` and
  `FromTimeSpan`; `RecurrenceRule.FromText`; `RecurrenceRuleBuilder` (with `RecurrenceFrequencyValue` and
  `RecurrenceSkipValue`).
- Later: ADD, to-do assignment and free/busy (Q-F1, Q-F5, Q-F7).

**Audit B findings (D-553, D-566), r4.**
- `CancelOccurrence` and `RemoveAttendees` carry everything a CANCEL may carry, and a changed occurrence's cancel is
  written from its own copy. Every cancel notes what it leaves out (`PimWarningCode.LeftOutOfMessage`).
- Refused, never altered: a lone UTF-16 surrogate, a lone CR, an empty UID, DTEND not later than DTSTART (across
  zones too), DTEND and DTSTART of different value types, a negative DURATION or a timed one on a DATE, an address
  with whitespace, a parameter or attendee given twice, a calendar component inside the event.
- Noted (`PimWarningCode.UnusualValueWritten`): CRLF line breaks, a UID with spaces around it, an empty category.
- Reader: `OverrideNotAnOccurrence` for an override whose RECURRENCE-ID is not an occurrence, and `RangeNotSupported`
  for a RANGE other than THISANDFUTURE (read as a single change).
- VTIMEZONE: refused when the system's open-ended rule disagrees with its own listed changes (Cairo, Jerusalem, Nuuk,
  Santiago on Linux). The self-check no longer refuses zones by mistake (America/Vancouver and others).
- `CalendarInviteOptions.CalendarProperties` and `InviteProperty.From`; `FromEvent` keeps RSVP spellings and
  multi-date RDATE/EXDATE lines as read; DECLINECOUNTER echoes the attendee line as read.

**Auditor-2 findings on r4 (D-614), r5.**
- A THISANDFUTURE cancel lists everyone it cancels: the attendees of later changed occurrences, and the series'
  attendees when a later plain occurrence remains. New `PimWarningCode.AddedToMessage` notes what it adds; the later
  changed occurrences it covers are noted too. Its RRULE note now says "every later one".
- Raw properties are checked with the typed fields: a raw DURATION or DTEND that pairs with the other, a raw ATTENDEE
  that repeats one, and VERSION, PRODID, METHOD or CALSCALE inside the event are refused; a second RRULE is noted.
- A calendar component is refused at any depth inside the event.
- DECLINECOUNTER echoes the attendee line byte for byte, optional quotes included.

**Auditor-2 findings on r5 (D-635), r6.**
- A VALARM directly inside a VALARM is refused in every writer, with the path named (RFC 5545 §3.6.6).
- Refusal messages say "An" before a vowel ("An AVAILABLE cannot be inside a VEVENT").

## 0.2.0 (2026-12-24)

Nothing is dropped or skipped silently (D-505 self-inventory, D-507). New public members only; nothing is removed or
renamed.

**Changed output** (wrong before)
- **SKIP (RFC 7529).** With `RSCALE=GREGORIAN`, `SKIP=BACKWARD` and `SKIP=FORWARD` now move a date that does not exist
  to the day before or the next day; 0.1.0 ignored SKIP and left those dates out. OMIT, the default, is unchanged.
- **RDATE periods.** An occurrence from `RDATE;VALUE=PERIOD` now ends at the period's end (or start plus duration);
  0.1.0 gave it the series length. New: `CalendarPeriod`, `CalendarRecurrence.ExtraPeriods`.
- **vCard writer.** `BEGIN:x` / `END:x` lines inside a card (other than VCARD) are now written as read; 0.1.0 dropped
  them. A program-made `BEGIN:VCARD` or `END:VCARD` property is not written and is noted (`DuplicateProperty`).
- **Expand.** An override moved into the window but left out because `MaxOccurrences` was full now sets `Truncated`
  and `Reason`. When two overrides name the same occurrence, only the later one is used on every path.
- **Display text** now says WKST, SKIP, and the names of rule parts it does not describe.
- **vCard 2.1 folding (D-511, Auditor-2 PV-01, PV-02).** vCard 2.1 folds by RFC 822, which keeps the whitespace: a
  folded 2.1 value now keeps its space ("Allergic to penicillin"; 0.1.0 read "Allergic topenicillin"). A
  quoted-printable soft break followed by a folded line now reads as RFC 2045 says ("Ward=" / " 41" is "Ward 41";
  0.1.0 read "WardA", turning two digits into a letter). 3.0 and 4.0 unfolding is unchanged; the soft-break-then-fold
  case is warned there (`QuotedPrintableFolded`). Base64 data is not affected. A kept 2.1 fold space that looks added
  by the producer (next to other whitespace, or starting the value) is warned (`FoldWhitespaceKept`, D-514); the value
  is never altered.
- **vCalendar 1.0 folding (D-516, F-2).** The calendar reader shares the line reader, so the same rule now applies to
  VERSION:1.0 calendars (a versit format that folds by RFC 822): folded values keep their whitespace, and a
  quoted-printable soft break before a folded line reads as RFC 2045 says ("Ward 41", not "WardA"). In iCalendar 2.0
  the RFC 5545 unfolding is unchanged, and the soft-break-then-fold case is warned (`QuotedPrintableFolded`).
  Each calendar's VERSION decides wherever it stands in the calendar, even after the events (D-518, R-1); a
  calendar with no VERSION unfolds as 2.0, and the warning says so.
- **Expand (D-511).** An override moved into the window from a day excluded by `EXDATE;VALUE=DATE` is now left out, as
  the main pass already did (warned `OverrideExcluded`).

**New warnings**
- `OccurrenceResult.Warnings` and `WarningsNotRecorded`; `CalendarRecurrence.MaxExpandWarnings` (1,000). `Reason` is
  unchanged.
- New `PimWarningCode` values, added at the end: `RecurrencePartIgnored`, `RangeNotApplied`, `OverrideExcluded`,
  `DuplicateOverride`, `LeapSecondSkipped`, `OccurrenceEndOutOfRange`, `TimeZoneObservanceIncomplete`,
  `TimeZoneRuleIgnored`, `ExpansionIncomplete`, `QuotedPrintableFolded`, `FoldWhitespaceKept`.
- vCard: a second VERSION line is warned when read and noted when written (`DuplicateProperty`).
- iCalendar reader: an RDATE period whose end cannot be read is warned (`InvalidValue`).
- Scheduling: a VJOURNAL or VFREEBUSY in a METHOD message is listed in `Problems`, and so is METHOD:COUNTER,
  DECLINECOUNTER, REFRESH or ADD (RFC 5546 methods that are not described; `Method` stays `Other`, PUBLISH unchanged).

## 0.1.0 (2026-12-08)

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
