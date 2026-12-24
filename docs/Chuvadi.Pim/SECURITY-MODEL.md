# Chuvadi.Pim security model

The input is untrusted: contacts and invites come as mail attachments from anyone.

## What the library never does
- **No network.** No URI (PHOTO, LOGO, ATTACH, URL, CONFERENCE, TZURL) is fetched; they are returned as text.
- **No disk.** No path from the input is used. The only outside data read is the OS time-zone database, and only
  when a TZID has no usable VTIMEZONE in the file. `CalendarTimeOptions.UseSystemTimeZones = false` turns that off.
- **No actions.** Alarms are not scheduled, nothing is executed, and nothing is sent: a REPLY is only written when the
  app asks for one, and the app sends it.
- **No process state.** No encoding provider is registered (`Encoding.RegisterProvider` is never called), and there
  is no mutable static state.

## Resource limits
They are on by default (GUIDE.md). Every structural limit throws before memory is spent on it:
- the input is checked first, and a stream is read under the cap;
- lines are capped while they are unfolded;
- cards and components are counted at BEGIN;
- parameters are counted while parsing.

Inline binary data larger than its cap is not decoded at all: its size is worked out from the base64 length.

Warning lists are bounded too: the reader's by `MaxWarnings`, and `Expand`'s (0.2.0) by
`CalendarRecurrence.MaxExpandWarnings` (1,000); the rest are counted, not listed. Each expansion warning that can
repeat (a leap second, an end past year 9999) is listed once.

## Time
- **Linear reading:** reading is linear in the input. (A test reads a million one-space continuation lines inside a 10-second bound.)
- **Bounded recurrence:**
  - Expansion is bounded by a work budget, so a rule that never matches (`BYMONTH=2;BYMONTHDAY=30`) or steps by the
    second stops.
  - A window far from DTSTART is reached by jumping ahead when the rule has no COUNT.
  - A VTIMEZONE that cannot be evaluated within the budget is tried once, then the OS zone of that name is used.
  - Rules at the edges of the representable dates (year 1, year 9999) stop cleanly.

## Stack
There is no recursion on input structure:
- nesting is handled with explicit stacks (20,000 nested components read on a 256 KB thread);
- the writer builds nested cards bottom-up with cycle detection;
- each nested level doubles the escaping, so the writer caps nesting (4 by default);
- the reply writer echoes a VTIMEZONE with an explicit stack too (20,000 nested components on a 256 KB thread).

The reply writer adds no limit of its own: it echoes lines the reader already bounded. Checking an occurrence for
`Write(series, originalStart, …)` runs under the same recurrence budget as `Expand`, and a check that runs out
throws `OccurrenceBeyondLimit` instead of answering wrongly.

## Errors
For any input the only exceptions are `PimFormatException`, its subclass `PimLimitExceededException`, and
`OperationCanceledException`. Writing back what was read may also throw `PimWriteException`, when a card cannot be
written without losing data (D-431), or a REPLY cannot be written without making up a value it must echo. Mutation-fuzz tests check this:
- every run: 5,000 inputs;
- on demand, with `CHUVADI_FUZZ_LONG=1`: 320,000 inputs.

They read the inputs as bytes and as text, write back what was read in both versions, resolve times, expand every
recurrence, describe each as a scheduling message, and write a REPLY for every event (whole, and for one occurrence).

## Found and fixed while hardening (0.1.0)
1. **A VTIMEZONE observance with `FREQ=SECONDLY` took 21 s for one invite.** Every time lookup re-ran the full work
   budget. A failed zone is now evaluated once: 8 ms.
2. **A YEARLY rule reaching 31 Dec 9999 overflowed `DateTime` (an undocumented exception).** The day loop is now
   counted, and the edges stop cleanly.
3. **Nested cards in the writer recursed, and their escaping grew as 2^depth.** They are now built bottom-up, with a
   nesting cap. Past the cap, or in a loop, the writer throws `PimWriteException` instead of writing an empty value
   (D-431).
4. **A VTIMEZONE offset with seconds (`TZOFFSETTO:+053012`) or beyond ±14 hours threw an undocumented
   `ArgumentException`** when a time was resolved: RFC 5545 allows both, `DateTimeOffset` does not. Found by the long
   fuzz run for candidate 3. The instant is now exact and given in UTC when the offset cannot be carried.
