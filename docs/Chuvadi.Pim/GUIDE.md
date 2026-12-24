# Chuvadi.Pim guide (0.3.0)

vCard 2.1, 3.0 and 4.0 reading and writing, and iCalendar reading, for apps that import and export contacts and show
invites. Pure BCL, no NuGet dependencies, no network, no disk (see the time-zone note), trimmable and NativeAOT-safe.

Namespaces: `Chuvadi.Pim.Contacts` (vCard), `Chuvadi.Pim.Calendars` (iCalendar), `Chuvadi.Pim` (exceptions, warnings).

## Contacts

```csharp
using Chuvadi.Pim.Contacts;

VCardReadResult r = VCardReader.Read(attachmentBytes);   // or a Stream, or a string you already decoded
foreach (VCard c in r.Cards)
{
    Console.WriteLine(c.FormattedName);
    foreach (VCardEmail e in c.Emails) Console.WriteLine($"{e.Address} {string.Join(",", e.Types)} {(e.IsPreferred ? "*" : "")}");
    foreach (VCardPhone p in c.Phones) Console.WriteLine(p.Number);
    if (c.Photo?.Data is { } jpeg) ShowImage(jpeg);
}
foreach (PimWarning w in r.Warnings) Log(w);          // problems are reported, never hidden
```

- **Everything is kept.** `VCard.Properties` holds every line in order, unknown and vendor properties (X-ABLabel,
  X-MS-…) included. The typed views (`Name`, `Emails`, `Phones`, `Addresses`, `Organization`, `Birthday`, `Photo`,
  `Nicknames`, `Categories`, `Notes`, `Urls`, `InstantMessaging` …) read from it.
- **Three forms of a value:**
  - `RawValue`: as in the file;
  - `EscapedValue`: decoded, with the escapes still in, which is what the writer writes back;
  - `Value` and `Components`: with the escapes removed.
- **Nothing is changed.** Values are never trimmed or normalised, and phone numbers are given as written. Dates are
  given as `VCardDate`, which keeps partial dates (`--0412`) and text (`circa 1800`).
- **Groups** (Apple's `item1.`) are on `VCardProperty.Group`. A 2.1 `AGENT` written as nested lines is on
  `VCardProperty.EmbeddedCard`. A nested card that does not follow an empty property is read as a top-level card,
  after the card it was in, with a warning naming both (D-431). Nothing is added to the outer card.
- **Names are kept exactly as written**, spaces included (`TEL ;TYPE=work`); looking them up ignores case and
  surrounding spaces.

### Writing

```csharp
var card = new VCard { FormattedName = "Asha Menon" };
card.SetName("Menon", "Asha");
card.AddEmail("asha@example.com", "work");
card.Properties.Add(VCardProperty.FromBinary("PHOTO", jpegBytes, "image/jpeg"));
var options = new VCardWriterOptions { Version = VCardVersion.V30 };   // 3.0 is the default
byte[] vcf = VCardWriter.Write(new[] { card }, options);
foreach (PimWarning note in options.ConversionNotes) Log(note);
```

- **Output form:** UTF-8, CRLF line ends, folded at 75 octets without splitting a character.
- **Same version:** a card read in the version you write keeps its exact parameters and escaped values.
- **Another version:**
  - The mappings RFC 6350 defines are applied:
    - `TYPE=pref` and `PREF=1`;
    - `ENCODING=b` and a `data:` URI;
    - a 3.0 `LABEL` and the 4.0 ADR `LABEL` parameter;
    - 2.1 bare parameters, quoted-printable and CHARSET forms.
  - A property with no counterpart is kept as written.
  - Every change is listed in `ConversionNotes`.
  - Values never change. Required properties that are missing are reported, not invented.
- **The writer never blanks, skips or drops data (D-431).** When a card cannot be written in full, it throws
  `PimWriteException` and writes nothing. `Problem` says why; `CardNumber`, `PropertyName`, `LineNumber`, `Depth`,
  `ParameterName` and `Character` say where:
  - `MalformedProperty`: a property read from a malformed line. Fix it, or remove it from `Properties` on purpose.
  - `CharacterNotWritable`: a double quote or a line break in a parameter value, which vCard 3.0 cannot carry. Write
    4.0, or change the value.
  - `NestingTooDeep`: a nested card deeper than `MaxNestingDepth` (default 4). Raise the limit to write it.
  - `NestingLoop`: a card nested inside itself. It always throws.
  - `EmbeddedCardWithValue`: a property with both a nested card and a value.

**Folding.** vCard 2.1 values keep the whitespace of a fold (RFC 822); 3.0 and 4.0 remove it (RFC 2425, RFC 6350). A
quoted-printable soft break followed by a folded line reads as RFC 2045 says in 2.1, and is warned
(`QuotedPrintableFolded`) in 3.0 and 4.0 (0.2.0). A kept 2.1 fold space that stands next to other whitespace or
starts the value is warned (`FoldWhitespaceKept`); the value stays exactly as read. vCalendar 1.0 files follow the
same RFC 822 rule as vCard 2.1; iCalendar 2.0 files unfold as RFC 5545 says, with the soft-break case warned. Each
calendar's VERSION decides wherever it is written in that calendar (a first pass finds it before anything is decoded).

## Calendars

```csharp
using Chuvadi.Pim.Calendars;

CalendarObject cal = CalendarReader.Read(icsBytes).Calendars[0];   // a VCALENDAR
var resolver = new CalendarTimeResolver(cal);          // the file's VTIMEZONE first, then the OS database
foreach (CalendarEvent e in cal.Events)
{
    ResolvedTime start = resolver.Resolve(e.Start!.Value);
    Console.WriteLine($"{e.Summary}: {start.Instant} ({start.Source})");
    if (e.Recurrence is { } rec)
    {
        Console.WriteLine(rec.ToDisplayText());          // "Every week on Monday and Wednesday, until 31 Dec 2026"
        OccurrenceResult next = rec.Expand(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(60), resolver);
        foreach (CalendarOccurrence o in next.Occurrences) Console.WriteLine(o.Start.Instant);
    }
}
```

- **Model:** the model is read-only and keeps every component and property as written. It covers:
  - `METHOD` (RFC 5546);
  - organizer and attendees, with role, status and RSVP;
  - alarms (shown, never acted on);
  - attachments (URIs are never fetched);
  - `CONFERENCE` and `COLOR` (RFC 7986);
  - Outlook's HTML description (`HtmlDescription`): pass it through Chuvadi.Markup's sanitizer before showing it.
- **Times:**
  - `CalendarDateTime` is the value as written (all-day, floating, UTC or zoned).
  - `CalendarTimeResolver` turns it into an instant:
    - With the file's VTIMEZONE, a time that occurs twice is the first one, and a time in a gap uses the offset before
      the gap (RFC 5545 §3.3.5).
    - Without a usable VTIMEZONE, the OS zone of that name is used (IANA or Windows name).
    - Otherwise the time is `Unresolved` and shown as written, never guessed.
  - Floating times get an instant only if you give `CalendarTimeOptions.FloatingTimeZone`.
- **Repetition:**
  - Every RRULE part of RFC 5545 is supported (BYxxx, BYSETPOS, WKST), together with RDATE, EXDATE, the old EXRULE and
    RECURRENCE-ID overrides.
  - DTSTART always counts as the first occurrence.
  - `Expand` is bounded by `MaxOccurrences` (1,000) and a work budget (`MaxRecurrenceIterations`, 1,000,000), and says
    when it stopped (`Truncated`, `Reason`). RSCALE rules (non-Gregorian) are kept, not expanded.
  - **SKIP (RFC 7529, 0.2.0):** with `RSCALE=GREGORIAN`, `SKIP=BACKWARD` moves a date that does not exist (31 February,
    29 February in a common year) to the day before, and `SKIP=FORWARD` to the next day; `OMIT`, the default, leaves it
    out. The move comes after BYMONTHDAY and before BYDAY, BYSETPOS, COUNT and UNTIL (RFC 7529 §4.1); a day reached
    twice is one occurrence. SKIP without RSCALE is not allowed by RFC 7529 and is ignored, with a warning.
  - **RDATE periods (0.2.0):** `RDATE;VALUE=PERIOD` values are in `ExtraPeriods` (their starts stay in `ExtraDates`).
    An occurrence that comes from a period ends at the period's end, or its start plus its duration.
- **Nothing is skipped silently (D-507).** What `Expand` could not apply is in `OccurrenceResult.Warnings`
  (`PimWarning`, at most `CalendarRecurrence.MaxExpandWarnings`, then counted in `WarningsNotRecorded`):
  - `ExpansionIncomplete`: every reason it stopped or could not run (the first is also `Reason`);
  - `RangeNotApplied` (0.2.0 only): an override with `RANGE=THISANDFUTURE` replaced its own occurrence only. From
    0.3.0 such an override moves every later occurrence by its wall-clock change of time and gives it its length
    (RFC 5545 §3.8.4.4). The moved occurrence's `Range` is that override, and its `OriginalStart` is still the rule's;
  - `OverrideExcluded`: an override whose RECURRENCE-ID is also an EXDATE is left out with it;
  - `DuplicateOverride`: two overrides name the same occurrence (written differently); the later is used;
  - `LeapSecondSkipped`: `BYSECOND=60` cannot be represented;
  - `OccurrenceEndOutOfRange`: an end past year 9999; that occurrence has no end.

  The reader warns about the rest: `RecurrencePartIgnored` (an RRULE part that does not change the dates: an x-name, an
  unknown part, SKIP without RSCALE), `DuplicateOverride` (the same RECURRENCE-ID twice), `TimeZoneObservanceIncomplete`
  (a STANDARD or DAYLIGHT with no DTSTART, TZOFFSETFROM or TZOFFSETTO) and `TimeZoneRuleIgnored` (an observance RRULE
  that cannot be read or is not supported).
- **Display text** is English. The parsed rule (`RecurrenceRule`) is public for other languages. From 0.2.0 it also
  says WKST ("weeks start on Sunday"), SKIP, and the names of rule parts it does not describe.

## Invitations: reading and replying (iTIP, RFC 5546; D-435, D-436)

The library describes scheduling messages and writes replies; it keeps no calendar store and sends no mail. The app
puts the reply in the `text/calendar; method=REPLY` part of its mail (iMIP, RFC 6047).

```csharp
CalendarObject cal = CalendarReader.Read(icsBytes).Calendars[0];
SchedulingMessage? m = SchedulingMessage.From(cal);           // null when the file has no METHOD
foreach (SchedulingItem i in m!.Items)
{
    // New or updated? The app passes what it holds for this UID (and RECURRENCE-ID).
    SchedulingOrder order = SchedulingItem.Compare(i, knownSequence: 2, knownStamp: storedStamp);
    foreach (SchedulingResponse r in i.Responses) Console.WriteLine(r.ToDisplayText());   // "Arjun Rao accepted"
}

var options = new CalendarReplyOptions("-//Example Corp//Mail 2.0//EN") { Comment = "Running 5 minutes late" };
CalendarReply reply = CalendarReplyWriter.Write(cal.Events[0], "me@example.org", ReplyStatus.Accepted, DateTimeOffset.UtcNow, options);
byte[] body = reply.ToUtf8();                                  // the text/calendar; method=REPLY part
```

**Reading** (`SchedulingMessage.From`):
- **Method:** REQUEST, CANCEL, REPLY, or Other (PUBLISH, COUNTER, REFRESH …, shown only). `MethodText` is as written.
- **Items:** one `SchedulingItem` per VEVENT and VTODO, in file order. A series and each changed occurrence (with
  RECURRENCE-ID) are separate items. Each has UID, `Sequence` (0 when absent) and `SequenceText` as written,
  `RecurrenceId`, `IsThisAndFuture` (RANGE, shown, not expanded) and DTSTAMP.
- **REPLY:** `Responses` gives each ATTENDEE's PARTSTAT, the COMMENT, and an English `ToDisplayText()`.
- **CANCEL:** `CancelsWholeSeries` is true when there is no RECURRENCE-ID. `CancelledAttendees` lists the attendees the
  CANCEL names, as written; compare it with the list you hold.
- **Newer or older:** `SchedulingItem.Compare` follows RFC 5546 §2.1.5. A higher SEQUENCE is newer; with an equal
  SEQUENCE, the later DTSTAMP is newer. It only answers.
- **Problems:** where a message breaks RFC 5546 §3.2 for its method (a REQUEST with no ORGANIZER, a REPLY with two
  ATTENDEEs, a CANCEL with no SEQUENCE …), `Problems` lists `SchedulingProblem` warnings with line numbers. Nothing
  throws.

**Writing a REPLY** (`CalendarReplyWriter.Write`):
- **What it writes:** PRODID (yours, required), VERSION:2.0, METHOD:REPLY, then one VEVENT with:
  - UID, SEQUENCE, RECURRENCE-ID, ORGANIZER, DTSTART, DTEND or DURATION, and SUMMARY, **echoed exactly as received**;
  - the replier's ATTENDEE line, as received with **only PARTSTAT** set (added after the last parameter if the line had
    none; RSVP and every other parameter kept);
  - DTSTAMP, the reply time you pass, in UTC (never the request's);
  - COMMENT from `options.Comment`, if given.

  It also echoes CALSCALE if present, and every VTIMEZONE those lines use, whole.
- **What "exactly as received" means:** the received line, unfolded, written back with the same name, the same
  parameters (names, values, order, quotes) and the same value text, escapes included. Only the folding (75 octets) and
  the line ends may differ. Other attendees are not written: a REPLY has one ATTENDEE.
- **Matching the replier:** `attendee` is compared with each ATTENDEE value, without "mailto:" and ignoring case. If two
  lines match, the first is answered, with an `AttendeeMatchedTwice` note.
- **A replier not on the list** (invited through a group, or forwarded): an ATTENDEE line is added,
  `ATTENDEE;PARTSTAT=…:mailto:<address>`, with `CN` from `options.AttendeeName` if set. "mailto:" is added only when
  the address has no scheme. The note `AttendeeAdded` says so.
- **A TZID with no VTIMEZONE** in the request: the line is echoed and no VTIMEZONE is written (none is made up), with a
  `TimeZoneNotInRequest` note.
- **One occurrence:** pass the changed copy (the VEVENT with RECURRENCE-ID) to reply to it. To reply to an occurrence
  that has no changed copy, use `Write(series, originalStart, …)` or `Write(series, occurrence, …)`, which take the
  start the rule gives (`CalendarOccurrence.OriginalStart`).
  - The occurrence is checked against the event's own DTSTART, RRULE and RDATE, minus EXDATE and EXRULE.
  - RECURRENCE-ID is then written in DTSTART's form: its TZID and VALUE parameters as written, and the value as local
    time, UTC "Z", a date, or floating.
  - DTSTART and DTEND are written for that occurrence too (D-438). Each is the invite's own line, parameters as
    written, with only the value changed: DTSTART to the occurrence's start, DTEND to its end as `Expand` gives it
    (the start plus the series' length), in DTEND's form. A DURATION line is echoed as received. Outlook refuses a
    reply to one occurrence without DTSTART; RFC 5546 leaves it optional.
  - If the request has a changed copy of that occurrence, the copy is answered (`OverrideUsed`).
- **Refusals:** the writer never makes up a value it must echo. When it cannot write the reply that way it throws
  `PimWriteException` and writes nothing:
  - `NotARequest`: the METHOD is not REQUEST;
  - `MissingUid`, `MissingOrganizer`;
  - `NotICalendar20`: VERSION is not 2.0, or a line to echo is quoted-printable;
  - `MalformedProperty`: a line to echo is malformed, holds bytes that are not valid text, or the replier's line has
    PARTSTAT twice;
  - `CharacterNotWritable`: a control character in the comment, PRODID or name;
  - `NotAnOccurrence`: the date-time is not an occurrence, the event does not repeat, or the event is itself a changed
    copy;
  - `OccurrenceBeyondLimit`: the recurrence budget (`CalendarReplyOptions.TimeOptions.MaxRecurrenceIterations`) ran out
    first.
- **Not done** (D-435): delegation, REFRESH, VTODO replies, and any calendar store. The organiser's messages
  (REQUEST, CANCEL, DECLINECOUNTER, PUBLISH) are written from 0.3.0; see "Organising meetings" below.

### The other RFC 5546 methods (0.3.0)
- `Method` is `Publish`, `Add`, `Refresh`, `Counter` or `DeclineCounter` for those METHODs (`Other` for X- methods).
- Each item is checked against the method's RFC 5546 table, §3.2 for VEVENT and §3.4 for VTODO. Anything missing, or
  present when the table says it must not be, is a `SchedulingProblem`. Nothing is removed.
- **A COUNTER:**
  - `item.Proposal` shows what the attendee proposes, and `item.Proposal.Changes(heldEvent)` lists what differs from
    your copy, compared as written.
  - Accepting means sending a new REQUEST; declining means sending a DECLINECOUNTER. Both are the app's.

## Organising meetings: invites, updates, cancels (0.3.0; D-520, D-529)

Build a `CalendarInvite` and write it with `CalendarInviteWriter`. Every message is read back with this library and
checked against RFC 5546's table for its METHOD before it is returned. What cannot be written as given is refused with
`PimWriteException`; nothing is cleaned, dropped or made up.

```csharp
var invite = new CalendarInvite("board-2027@hospital.example")
{
    Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 9, 0, 0), "Asia/Kolkata"),
    End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 10, 0, 0), "Asia/Kolkata"),
    Summary = "Tumour board",
    Organizer = new InviteAddress("chair@hospital.example") { CommonName = "Dr. Chair" },
};
invite.Attendees.Add(new InviteAttendee("a@hospital.example") { Role = "REQ-PARTICIPANT", ParticipationStatus = "NEEDS-ACTION", Rsvp = true });
invite.Rules.Add(new RecurrenceRuleBuilder(RecurrenceFrequencyValue.Weekly) { Count = 10 }.Build());
invite.Alarms.Add(InviteAlarm.Before(TimeSpan.FromMinutes(15)));
invite.Conferences.Add(new InviteConference("https://meet.example/j/123") { Label = "Join" });

var options = new CalendarInviteOptions("-//Hospital//Scheduler 1.0//EN", DateTimeOffset.UtcNow);
CalendarMessage request = CalendarInviteWriter.Request(invite, options);
// request.ToUtf8() is the body of the text/calendar part; request.ContentType its MIME type (RFC 6047).
```

**Messages**
- `Request(invite, options, previous?)`: a new meeting or an update: the series and every changed occurrence in
  `Overrides`.
- `RequestOccurrence(invite, recurrenceId, …)`: one changed occurrence only.
- `Cancel(invite, …)`: the whole meeting (STATUS:CANCELLED).
- `CancelOccurrence(invite, recurrenceId, thisAndFuture, …)`: one occurrence, or it and every later one
  (RANGE=THISANDFUTURE). It is written from that occurrence's changed copy when there is one (its own summary,
  times and attendees), else from the series with the occurrence's own DTSTART and DTEND.
- `RemoveAttendees(invite, addresses, …)`: a CANCEL to the people taken off (only their ATTENDEE lines, no STATUS).
- Every cancel carries everything else a CANCEL may carry: description, location, URL, categories, join links,
  additional properties (CONTACT, ATTACH, COMMENT, X- lines) and additional components.
- A THISANDFUTURE cancel also cancels every later changed occurrence, so it lists everyone it cancels (RFC 5546
  §3.2.5): the attendees of each later changed occurrence, and the series' attendees when a later occurrence that is
  not changed remains. What it adds is noted (`AddedToMessage`), and so are the later changed occurrences it covers.
- `DeclineCounter(counter, invite, options)`: the answer to an attendee's COUNTER; the reason goes in
  `options.Comment`. Accepting a counter is a new `Request` with the changed times.
- `CalendarFileWriter.Write(invites, options)`: a plain .ics file (no METHOD); `Publish(invites, options)`: METHOD:PUBLISH,
  which refuses attendees.

**SEQUENCE** (approved choice Q-F2). The app sets it. Pass the previous version and the writer refuses an update whose
SEQUENCE is too low: `InviteChanges.Compare(previous, updated)` lists the changes that need a higher one (DTSTART,
DTEND, DURATION, RRULE, RDATE, EXDATE, STATUS, of the series or any changed occurrence) and the minimum. A CANCEL
always needs SEQUENCE above 0, and above the previous one when given. DECLINECOUNTER echoes the invite's.

**Answers** (Q-F3). Attendees' PARTSTAT and RSVP are written as the app sets them. After a reschedule,
`InviteChanges.ResetAnswers(invite)` sets every attendee but the organiser to NEEDS-ACTION with RSVP=TRUE; the writer
never does this on its own.

**Time zones** (Q-F4). Every TZID used gets a VTIMEZONE: the app's own text from `TimeZoneDefinitions` (written as
given) or, when there is none, one built from the operating system's zone data. A built VTIMEZONE is read back and
compared with the system on dates either side of every change for 30 years; if any date differs, or the system does
not know the zone, the write is refused with `TimeZoneNotWritable`. Give a definition yourself to write it anyway.
A zone is also refused when the system's rule for the years after its last listed change disagrees with the
system's own listed changes (D-566 P-6). On Linux this is so today for Africa/Cairo, Asia/Jerusalem (Asia/Tel_Aviv),
America/Nuuk (America/Scoresbysund) and America/Santiago, whose rules change at 24:00 or later, or before 00:00:
.NET reads them a day out from 2038, and a VTIMEZONE built from that would be a day out once a year.

**Updating something received.** `CalendarInvite.FromEvent(readEvent)` makes an invite from an event read with
`CalendarReader`. What the model types is copied, and written back in this library's order and spelling (the values
are the same). Everything else goes into `AdditionalProperties` / `AdditionalComponents` exactly as read and is
written back exactly: properties with parameters the model cannot carry, an RSVP spelled other than TRUE or FALSE,
RDATE and EXDATE lines with several dates, X- properties, alarms and X- components. DTSTAMP is not carried; it is the
time of each message. The calendar's own properties (X-WR-CALNAME, CALSCALE, other lines outside the event) are not
the event's: add them to `CalendarInviteOptions.CalendarProperties` with `InviteProperty.From` to write them again.
DECLINECOUNTER echoes the attendee's ATTENDEE line exactly as read: parameters in their order and quoting, and the
value's spelling.

**Meeting platforms.** Join links and dial-ins go in `Conferences` (RFC 7986 CONFERENCE), with `Description`,
`Location` and `AdditionalProperties` for anything else (X- properties), so a meeting-platform layer can be added on
top without a change to the model.

**Refusals** (`PimWriteException.Problem`):
- `RequiredPropertyMissing`: RFC 5546 needs it for this message (named in `PropertyName`).
- `PropertyNotAllowed`: the message must not carry it (ATTENDEE in PUBLISH, REQUEST-STATUS in REQUEST, STATUS other
  than TENTATIVE or CONFIRMED in REQUEST). It is never removed for you.
- `SequenceNotIncremented`: see above.
- `NotAnOccurrence` / `OccurrenceBeyondLimit`: a RECURRENCE-ID that the series does not produce, or the recurrence
  budget ran out first. A RECURRENCE-ID must be in DTSTART's form (same kind and TZID).
- `TimeZoneNotWritable`: see above.
- `CharacterNotWritable`: a control character; a lone UTF-16 surrogate (it has no UTF-8 form); a carriage return
  not followed by a line feed (iCalendar has no way to carry one).
- `InvalidValue`: an address with whitespace in it, a URL or CONFERENCE without a scheme, a bad name, DTEND and
  DURATION both set, PRIORITY outside 0–9, a property or parameter given twice, the same attendee twice, a VEVENT or
  other calendar component inside the event; DTEND not later than DTSTART (compared as instants, so across zones
  too), DTEND and DTSTART of different value types (DATE and DATE-TIME, or floating and not), a negative DURATION,
  or a DURATION with hours on a DATE start (RFC 5545 §3.8.2.2, §3.8.2.5, §3.6.1).
- `RequiredPropertyMissing` also covers an empty UID.
- The checks treat `AdditionalProperties` and `AdditionalComponents` together with the typed fields: a raw DURATION
  beside DTEND (or a raw DTEND beside DURATION) and a raw ATTENDEE that repeats an attendee are refused like their
  typed forms; VERSION, PRODID, METHOD and CALSCALE are refused inside the event (CALSCALE and X- calendar lines go in
  `CalendarInviteOptions.CalendarProperties`); a VEVENT, VTODO, VTIMEZONE or other calendar component is refused at
  any depth inside the event, also inside an X- component or an alarm; and a VALARM directly inside a VALARM is refused
(RFC 5545 §3.6.6 gives an alarm no sub-components; an alarm inside an X- component is still written).

**Notes.** `CalendarMessage.Notes` lists what was done without refusing. Code `LeftOutOfMessage`: something the
message type does not carry: alarms in a CANCEL (RFC 5546 forbids VALARM there); the series' RRULE, RDATE, EXDATE
and EXRULE in a cancel of one occurrence; a STATUS that a cancel replaces with CANCELLED, or that a cancel to removed
attendees leaves out; changed occurrences in a cancel of the whole UID. Code `UnusualValueWritten`: a value written
as given that a client may treat differently: CRLF line breaks (they read back as LF), a UID with spaces around it,
an empty category, RRULE given more than once. Code `AddedToMessage`: something not on the item itself that the
message needs, such as the attendees of the later occurrences a THISANDFUTURE cancel covers.

**Later** (Q-F1, Q-F5, Q-F7): ADD, to-do assignment (VTODO), and free/busy (with the meeting platform).

## Encodings (D-427 §5, through the shared detector)

File level:
1. A byte-order mark wins.
2. Then the caller's `Encoding` (for example the MIME charset).
3. Then UTF-8 when the format requires it (vCard 4.0, iCalendar).
4. Then a strict UTF-8 check.
5. Then the fallback, Windows-1252 unless you give another.

Per property:
- A 2.1-style `CHARSET` uses the WHATWG labels, so ISO-8859-1 reads as windows-1252, as browsers do.
- Quoted-printable bytes are decoded first, then the charset is applied.
- Invalid bytes become U+FFFD. They are counted in `ReplacementCount` and reported as warnings.

## Limits (on by default; `ForTrustedInput()` turns them off)

| Limit | vCard | iCalendar | On breach |
|---|---|---|---|
| Input | 64 MiB | 32 MiB | throws |
| Cards / components | 100,000 | 100,000 | throws |
| Properties per card / component | 5,000 | 5,000 | throws |
| One unfolded line | 8 MiB | 8 MiB | throws |
| Parameters per property, values per parameter | 64, 64 | 64, 64 | throws |
| Nesting | 4 | 8 | throws |
| One inline binary value | 2 MiB | 4 MiB | that data is left out (`DataOmitted`), with a warning |
| Values in one BYxxx | — | 512 | throws |
| Warnings stored | 1,000 | 1,000 | further ones counted |
| Occurrences per `Expand` | — | 1,000 (`CalendarTimeOptions`) | stops, `Truncated` |
| Work per `Expand` / per VTIMEZONE | — | 1,000,000 steps | stops, `Truncated` |
| Writer nesting | 4 (`VCardWriterOptions.MaxNestingDepth`) | — | throws `PimWriteException`; raise the limit to write deeper |

Errors:
- `PimFormatException`, an `IOException` with `LineNumber`, is thrown for input with no `BEGIN:VCARD` /
  `BEGIN:VCALENDAR`, and with `Strict = true` for any problem that would otherwise be a warning.
- `PimLimitExceededException` (`LimitName`, `Limit`, `Actual`) derives from it.
- `OperationCanceledException` when the token is cancelled.
- Nothing else, for any input: this is mutation-fuzz tested.
- The writer throws `PimWriteException` (an `InvalidOperationException`) when it cannot write a card without losing
  data; see "Writing".

## Speed (one machine, Linux x64, .NET 10, Release)

| Work | Time |
|---|---|
| Read 10,000 contacts with 3 KB photos (41 MiB) | 0.52 s |
| Write them as 3.0 / 4.0 | 0.27 s / 0.36 s |
| Read a 1,000-event calendar | 11 ms |
| Expand a weekly event over 5 years through a VTIMEZONE (522 occurrences) | 44 ms |
| Expand a daily UTC rule over 5 years | 4 ms |
| Expand all 1,000 events for one month | 0.22 s |

## Trying real files

`dotnet run -c Release --project samples/Chuvadi.Pim.ManualTests -- <folder> [replier address]`:
- reads every .vcf and .ics in the folder and prints what was read, with what each invite, cancel or reply means;
- writes each contact file back as 3.0 and 4.0 into `<folder>\chuvadi-out`, for importing into Outlook, Google and
  Apple by hand;
- for each invite (METHOD:REQUEST), writes a REPLY accepting it, and for a repeating one a REPLY declining its second
  occurrence, from the address given (else the first attendee who is not the organiser). Send them to the organiser's
  account or import them there, and check the organiser's calendar shows the answer.

Nothing in the folder itself is changed.
