using System.Linq;
using System.Text;
using Chuvadi.Pim.Calendars;
using Chuvadi.Pim.Contacts;
using Chuvadi.Structured;

namespace Chuvadi.AndroidSmoke;

/// <summary>Uses Chuvadi.Pim and Chuvadi.Structured so that compiling this assembly proves the Android target can reference them.</summary>
public static class PimStructuredSmoke
{
    /// <summary>Reads a vCard, an iCalendar event and an XML document; true when all three read as expected.</summary>
    public static bool Read()
    {
        var card = VCardReader.Read(Encoding.UTF8.GetBytes("BEGIN:VCARD\r\nVERSION:4.0\r\nFN:Android\r\nEND:VCARD\r\n")).Cards.Single();
        var cal = CalendarReader.Read(Encoding.UTF8.GetBytes("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nSUMMARY:Android\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n")).Calendars.Single();
        var xml = StructuredReader.ReadXml(Encoding.UTF8.GetBytes("<a>Android</a>"));
        return card.FormattedName == "Android" && cal.Events.Single().Summary == "Android" && xml.Root!.Value == "Android";
    }
}
