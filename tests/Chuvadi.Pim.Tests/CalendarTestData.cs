namespace Chuvadi.Pim.Tests;

/// <summary>Invites shaped after what Outlook/Exchange, Google and Apple send. People and domains are fictional.</summary>
internal static class CalendarTestData
{
    // Outlook-style: Windows zone name, VTIMEZONE with 1601 onsets, X-MICROSOFT and X-ALT-DESC.
    internal static readonly string OutlookInvite = Helpers.Lf("""
        BEGIN:VCALENDAR
        METHOD:REQUEST
        PRODID:Microsoft Exchange Server 2010
        VERSION:2.0
        BEGIN:VTIMEZONE
        TZID:Eastern Standard Time
        BEGIN:STANDARD
        DTSTART:16010101T020000
        TZOFFSETFROM:-0400
        TZOFFSETTO:-0500
        RRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=1SU;BYMONTH=11
        END:STANDARD
        BEGIN:DAYLIGHT
        DTSTART:16010101T020000
        TZOFFSETFROM:-0500
        TZOFFSETTO:-0400
        RRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=2SU;BYMONTH=3
        END:DAYLIGHT
        END:VTIMEZONE
        BEGIN:VEVENT
        ORGANIZER;CN=Priya Nair:mailto:priya.nair@example.com
        ATTENDEE;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE;CN=Arjun Rao:mailto:arjun.rao@example.org
        ATTENDEE;ROLE=OPT-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE;CN="Rao, Meena":mailto:meena.rao@example.org
        DESCRIPTION;LANGUAGE=en-US:Agenda:\n1. Budget\, plan\n2. Next steps\n
        UID:040000008200E00074C5B7101A82E0080000000010A1B2C3D4E5F6
        RECURRENCE-ID;TZID=Eastern Standard Time:20261208T100000
        SUMMARY;LANGUAGE=en-US:Weekly review (moved)
        DTSTART;TZID=Eastern Standard Time:20261209T150000
        DTEND;TZID=Eastern Standard Time:20261209T160000
        SEQUENCE:2
        DTSTAMP:20261127T080000Z
        LOCATION;LANGUAGE=en-US:Room 4
        X-MICROSOFT-CDO-BUSYSTATUS:TENTATIVE
        END:VEVENT
        BEGIN:VEVENT
        ORGANIZER;CN=Priya Nair:mailto:priya.nair@example.com
        ATTENDEE;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE;CN=Arjun Rao:mailto:arjun.rao@example.org
        DESCRIPTION;LANGUAGE=en-US:Agenda:\n1. Budget\, plan\n2. Next steps\n
        RRULE:FREQ=WEEKLY;UNTIL=20261229T150000Z;INTERVAL=1;BYDAY=TU;WKST=SU
        EXDATE;TZID=Eastern Standard Time:20261222T100000
        UID:040000008200E00074C5B7101A82E0080000000010A1B2C3D4E5F6
        SUMMARY;LANGUAGE=en-US:Weekly review
        DTSTART;TZID=Eastern Standard Time:20261103T100000
        DTEND;TZID=Eastern Standard Time:20261103T110000
        CLASS:PUBLIC
        PRIORITY:5
        DTSTAMP:20261127T080000Z
        TRANSP:OPAQUE
        STATUS:CONFIRMED
        SEQUENCE:1
        LOCATION;LANGUAGE=en-US:Room 4
        X-ALT-DESC;FMTTYPE=text/html:<html><body><p>Agenda</p></body></html>
        BEGIN:VALARM
        DESCRIPTION:REMINDER
        TRIGGER;RELATED=START:-PT15M
        ACTION:DISPLAY
        END:VALARM
        END:VEVENT
        END:VCALENDAR
        """);

    // Google-style: IANA zone with a modern VTIMEZONE, conference, all-day event.
    internal static readonly string GoogleInvite = Helpers.Lf("""
        BEGIN:VCALENDAR
        PRODID:-//Google Inc//Google Calendar 70.9054//EN
        VERSION:2.0
        CALSCALE:GREGORIAN
        METHOD:REQUEST
        BEGIN:VTIMEZONE
        TZID:Asia/Kolkata
        X-LIC-LOCATION:Asia/Kolkata
        BEGIN:STANDARD
        TZOFFSETFROM:+0530
        TZOFFSETTO:+0530
        TZNAME:IST
        DTSTART:19700101T000000
        END:STANDARD
        END:VTIMEZONE
        BEGIN:VEVENT
        DTSTART;TZID=Asia/Kolkata:20261130T093000
        DTEND;TZID=Asia/Kolkata:20261130T100000
        DTSTAMP:20261127T040000Z
        ORGANIZER;CN=team@example.com:mailto:team@example.com
        UID:abc123@google.com
        ATTENDEE;CUTYPE=INDIVIDUAL;ROLE=REQ-PARTICIPANT;PARTSTAT=ACCEPTED;CN=Kavya;X-NUM-GUESTS=0:mailto:kavya@example.com
        CONFERENCE;VALUE=URI;FEATURE=VIDEO;LABEL=Join:https://meet.example.com/abc-defg-hij
        SUMMARY:Stand-up
        RRULE:FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;VALUE=DATE:20261225
        DTEND;VALUE=DATE:20261226
        UID:holiday@example.com
        SUMMARY:Holiday
        RRULE:FREQ=YEARLY
        END:VEVENT
        END:VCALENDAR
        """);
}
