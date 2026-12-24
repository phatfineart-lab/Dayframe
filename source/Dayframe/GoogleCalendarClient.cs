using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dayframe;

internal sealed partial class GoogleCalendarClient
{
    private const string Endpoint = "https://www.googleapis.com/calendar/v3/calendars/primary/events";
    private static string Stamp(DateTime time) =>
        new DateTimeOffset(time).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    private async Task<string> Send(HttpMethod method, string suffix, CancellationToken token,
        JsonObject? payload = null, string? version = null)
    {
        if (!Connected) throw new UnauthorizedAccessException();
        if (_access == null || _expires <= DateTime.UtcNow)
            await Exchange(new() { ["refresh_token"] = _account!.Refresh!, ["grant_type"] = "refresh_token" }, token);
        using var request = new HttpRequestMessage(method, Endpoint + suffix);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _access);
        if (version != null) request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(version));
        if (payload != null) request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.Unauthorized) { _access = null; throw new UnauthorizedAccessException(); }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(token);
    }

    private static DateTime ParseTime(JsonNode time) => time["date"] is JsonNode date
        ? DateTime.ParseExact(date.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture)
        : DateTimeOffset.Parse(time["dateTime"]!.ToString(), CultureInfo.InvariantCulture).LocalDateTime;

    public async Task<List<CalendarItem>> List(DateTime from, DateTime until, CancellationToken token)
    {
        const string fields = "nextPageToken,items(id,etag,summary,start,end,location,description,recurringEventId,status,locked,eventType,attendees(self),attendeesOmitted,organizer(self))";
        var query = "?singleEvents=true&orderBy=startTime&maxResults=500&maxAttendees=1&fields=" + Uri.EscapeDataString(fields)
            + "&timeMin=" + Uri.EscapeDataString(Stamp(from)) + "&timeMax=" + Uri.EscapeDataString(Stamp(until));
        var results = new List<CalendarItem>();
        string? page = null;
        do
        {
            var response = await Send(HttpMethod.Get, query + (page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page)), token);
            var data = JsonNode.Parse(response)!;
            foreach (var entry in data["items"]?.AsArray() ?? new JsonArray())
            {
                if (entry == null || entry["status"]?.ToString() == "cancelled" ||
                    entry["start"] == null || entry["end"] == null) continue;
                var editable = entry["locked"]?.GetValue<bool>() != true &&
                    entry["eventType"]?.ToString() is null or "default" &&
                    entry["organizer"]?["self"]?.GetValue<bool>() == true &&
                    entry["attendeesOmitted"]?.GetValue<bool>() != true && entry["attendees"]?.AsArray().Count is not > 0;
                results.Add(new CalendarItem(entry["summary"]?.ToString() ?? "", ParseTime(entry["start"]!),
                    ParseTime(entry["end"]!), entry["start"]!["date"] != null, entry["location"]?.ToString())
                {
                    Id = entry["id"]!.ToString(), Version = entry["etag"]!.ToString(),
                    Notes = entry["description"]?.ToString() ?? "", Recurring = entry["recurringEventId"] != null, Editable = editable
                });
            }
            page = data["nextPageToken"]?.ToString();
        } while (!string.IsNullOrEmpty(page));
        return results;
    }

    public async Task Write(CalendarItem? original, CalendarItem? updated, CancellationToken token)
    {
        if (original != null && (!original.Editable || string.IsNullOrEmpty(original.Version) ||
            !System.Text.RegularExpressions.Regex.IsMatch(original.Id, @"\A[A-Za-z0-9_-]+\z"))) throw new InvalidOperationException();
        var path = original == null ? "" : "/" + original.Id;
        if (updated == null)
        {
            await Send(HttpMethod.Delete, path, token, version: original!.Version);
            return;
        }
        JsonObject Time(DateTime t) => updated.AllDay
            ? new() { ["date"] = t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }
            : new() { ["dateTime"] = Stamp(t) };
        var changes = new JsonObject();
        if (original?.Title != updated.Title) changes["summary"] = updated.Title;
        if (original?.Location != updated.Location) changes["location"] = updated.Location;
        if (original?.Notes != updated.Notes) changes["description"] = updated.Notes;
        if (original?.Start != updated.Start || original.End != updated.End || original.AllDay != updated.AllDay)
        {
            changes["start"] = Time(updated.Start);
            changes["end"] = Time(updated.End);
        }
        if (original == null) changes["id"] = updated.Id;
        if (changes.Count > 0) await Send(original == null ? HttpMethod.Post : HttpMethod.Patch, path, token, changes, original?.Version);
    }
}
