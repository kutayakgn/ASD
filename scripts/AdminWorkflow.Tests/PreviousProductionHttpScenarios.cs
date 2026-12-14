using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YKBAfife.Data;
using YKBAfife.Models.Entities;

// Runs through the already-authenticated disposable HTTP application. This is
// intentionally separate from SQL guard tests: the response and rendered
// category choices must enforce the same rule before a DB exception occurs.
internal static class PreviousProductionHttpScenarios
{
    public static async Task RunAsync(HttpClient client, DbContextOptions<AfifeContext> options,
        Func<string, string> antiforgery, Action<bool, string> check)
    {
        await using var db = new AfifeContext(options);
        var normal = FormFixture("PPH001", false, "Normal HTTP director");
        var previous = FormFixture("PPH002", true, "Submitted true director must be cleared");
        var nullDirector = FormFixture("PPH003", false, null);
        db.Forms.AddRange(normal, previous, nullDirector);
        await db.SaveChangesAsync();
        var plays = await db.Plays.AsNoTracking()
            .Where(play => play.SourceFormId == normal.Id || play.SourceFormId == previous.Id || play.SourceFormId == nullDirector.Id)
            .ToDictionaryAsync(play => play.SourceFormId!.Value);
        check(plays.Count == 3, "HTTP candidate fixtures use real linked normal, previous-production and NULL-director Plays.");
        var normalPlay = plays[normal.Id];
        var previousPlay = plays[previous.Id];
        var nullPlay = plays[nullDirector.Id];
        check(await db.PlayAwardCategories.AsNoTracking().CountAsync(candidate => candidate.PlayId == normalPlay.Id &&
            candidate.AwardCategoryCode == 1002 && candidate.IsPublished && candidate.IsCurrent) == 1,
            "A normal HTTP fixture with a director has its real 1002 slot.");
        check(!await db.PlayAwardCategories.AsNoTracking().AnyAsync(candidate => candidate.PlayId == nullPlay.Id &&
            candidate.AwardCategoryCode == 1002 && (candidate.IsPublished || candidate.IsActive || candidate.IsCurrent)),
            "A normal HTTP fixture with NULL director has no usable 1002 slot.");

        var previousHtml = await Page(previousPlay);
        var normalHtml = await Page(normalPlay);
        var nullHtml = await Page(nullPlay);
        check(CategoryChoices(previousHtml).SequenceEqual(new[] { 1003, 1004, 1005, 1006 }),
            "The previous-production add-candidate dropdown renders only categories 1003-1006.");
        check(CategoryChoices(normalHtml).SequenceEqual(Enumerable.Range(1003, 9)),
            "The normal-production dropdown retains technical categories 1007-1011.");
        check(CategoryChoices(nullHtml).SequenceEqual(Enumerable.Range(1003, 9)),
            "An optional NULL director does not suppress technical categories for a normal production.");
        var token = antiforgery(previousHtml);
        var beforeForbidden = await CandidateSnapshot();
        foreach (var category in new[] { 1002, 1007, 1008, 1009, 1010, 1011 })
        {
            using var response = await Add(previousPlay, previousPlay.Id, category, "Rejected technical " + category);
            check(response.IsSuccessStatusCode && response.RequestMessage?.RequestUri?.AbsolutePath == "/oyunlar/" + previousPlay.Slug,
                "A tampered forbidden add follows the existing failure-popup redirect instead of returning a server error.");
            check(await CandidateSnapshot() == beforeForbidden,
                "The HTTP add guard rejects each excluded category without inserting or changing any candidate.");
        }
        foreach (var category in Enumerable.Range(1003, 4))
        {
            var name = "Allowed HTTP performer " + category;
            using var response = await Add(previousPlay, previousPlay.Id, category, name);
            check(response.IsSuccessStatusCode && await db.PlayAwardCategories.AsNoTracking().AnyAsync(candidate =>
                candidate.PlayId == previousPlay.Id && candidate.AwardCategoryCode == category && candidate.Candidate == name &&
                candidate.IsPublished && candidate.IsCurrent && candidate.IsActive),
                "Each permitted performer category can actually be added through authenticated HTTP.");
        }
        check(await ExcludedFieldsAreNull(previous.Id), "Allowed HTTP additions preserve all six excluded Form fields as SQL NULL.");

        var performer = await db.PlayAwardCategories.AsNoTracking().SingleAsync(candidate => candidate.PlayId == previousPlay.Id &&
            candidate.AwardCategoryCode == 1003 && candidate.IsPublished && candidate.IsCurrent);
        using (var response = await client.GetAsync($"adaylar/{performer.Id}/duzenle"))
            check(response.IsSuccessStatusCode, "An allowed previous-production candidate retains its edit screen.");
        using (var response = await Edit(performer.Id, "Edited HTTP performer", performer.Role!, previousPlay.Id))
            check(response.IsSuccessStatusCode && await db.PlayAwardCategories.AsNoTracking().AnyAsync(candidate =>
                candidate.Id == performer.Id && candidate.Candidate == "Edited HTTP performer" && candidate.PlayId == previousPlay.Id),
                "An allowed previous-production candidate can be edited through authenticated HTTP.");
        check(await ExcludedFieldsAreNull(previous.Id), "HTTP candidate editing does not repopulate excluded Director/technical data.");

        const string technicalName = "Allowed normal HTTP stage person";
        using (var response = await Add(normalPlay, normalPlay.Id, 1007, technicalName))
            check(response.IsSuccessStatusCode && await db.PlayAwardCategories.AsNoTracking().AnyAsync(candidate =>
                candidate.PlayId == normalPlay.Id && candidate.AwardCategoryCode == 1007 && candidate.Candidate == technicalName &&
                candidate.IsPublished && candidate.IsCurrent), "A normal production still accepts a technical candidate through HTTP.");
        var technical = await db.PlayAwardCategories.AsNoTracking().SingleAsync(candidate => candidate.PlayId == normalPlay.Id &&
            candidate.AwardCategoryCode == 1007 && candidate.Candidate == technicalName && candidate.IsPublished && candidate.IsCurrent);
        await CheckCastAsync();
        var beforeTampering = await CandidateSnapshot();
        using (var response = await Add(previousPlay, normalPlay.Id, 1007, "Mismatched normal play"))
            check(response.StatusCode == HttpStatusCode.NotFound && await CandidateSnapshot() == beforeTampering,
                "A previous-production slug cannot be combined with another normal PlayId to bypass the category guard.");
        using (var response = await Add(normalPlay, previousPlay.Id, 1007, "Mismatched previous play"))
            check(response.StatusCode == HttpStatusCode.NotFound && await CandidateSnapshot() == beforeTampering,
                "A normal slug cannot be combined with another previous-production PlayId to bypass the category guard.");

        // Edit uses the persisted candidate's parent/category, never an extra
        // posted PlayId or category field that is absent from the edit model.
        using (var response = await Edit(technical.Id, "Edited normal HTTP stage person", technical.Role!, previousPlay.Id))
            check(response.IsSuccessStatusCode && await db.PlayAwardCategories.AsNoTracking().AnyAsync(candidate =>
                candidate.Id == technical.Id && candidate.PlayId == normalPlay.Id && candidate.AwardCategoryCode == 1007 &&
                candidate.Candidate == "Edited normal HTTP stage person"),
                "A forged edit PlayId cannot move a normal technical candidate into the previous-production Play.");

        await SaveReprise(nullPlay, true);
        normalPlay = await SaveReprise(normalPlay, true);
        check(CategoryChoices(await Page(normalPlay)).SequenceEqual(CategoryChoices(previousHtml)),
            "A play edited to reprise offers the same categories as an existing reprise play.");
        var retired = await db.PlayAwardCategories.IgnoreQueryFilters().AsNoTracking().SingleAsync(candidate => candidate.Id == technical.Id);
        check(!retired.IsPublished && !retired.IsActive && !retired.IsCurrent,
            "The source transition retires the technical candidate before a stale edit URL is submitted.");
        var retiredSnapshot = await CandidateSnapshot();
        using (var response = await client.GetAsync($"adaylar/{technical.Id}/duzenle"))
            check(response.StatusCode == HttpStatusCode.NotFound, "A stale retired technical candidate has no editable GET screen.");
        using (var response = await Edit(technical.Id, "Stale forbidden edit", technical.Role!, normalPlay.Id))
            check(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest && await CandidateSnapshot() == retiredSnapshot,
                "A stale forbidden candidate POST is rejected and cannot change or reactivate historical data.");
        using (var response = await client.PostAsync($"adaylar/{technical.Id}/status", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["isActive"] = "true"
        })))
            check(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest && await CandidateSnapshot() == retiredSnapshot,
                "A stale forbidden status toggle cannot reactivate the retired candidate.");
        check(await ExcludedFieldsAreNull(normal.Id), "Stale candidate mutations leave the previous-production Form's six excluded fields NULL.");

        normalPlay = await SaveReprise(normalPlay, false);
        check(CategoryChoices(await Page(normalPlay)).SequenceEqual(Enumerable.Range(1003, 9)),
            "Switching reprise off restores the full set of manual candidate categories.");
        foreach (var category in Enumerable.Range(1007, 5))
        {
            var name = $"Technical candidate after reprise {category}";
            using var added = await Add(normalPlay, normalPlay.Id, category, name);
            check(added.IsSuccessStatusCode && await db.PlayAwardCategories.AsNoTracking().AnyAsync(candidate =>
                candidate.PlayId == normalPlay.Id && candidate.AwardCategoryCode == category &&
                candidate.Candidate == name && candidate.IsPublished && candidate.IsCurrent),
                $"Category {category} accepts a new candidate after switching reprise off.");
        }

        async Task<Play> SaveReprise(Play play, bool value)
        {
            var path = $"oyunlar/{play.Slug}/duzenle";
            var editHtml = await client.GetStringAsync(path);
            var selected = Regex.Matches(editHtml, @"<input\b[^>]*>")
                .Select(match => match.Value).Single(tag =>
                    tag.Contains("name=\"PreviousProductionVersion\"") && tag.Contains("checked"));
            check(selected.Contains($"value=\"{(!value).ToString().ToLowerInvariant()}\""),
                "Edit Play preselects the saved reprise value.");
            var fields = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = antiforgery(editHtml), ["Id"] = play.Id.ToString(),
                ["PlayName"] = play.PlayName, ["TheaterName"] = play.TheaterName,
                ["StatusCode"] = play.StatusCode.ToString(CultureInfo.InvariantCulture),
                ["JuriOylamaStatus"] = play.JuriOylamaStatus.ToString(), ["KunyeGirisStatus"] = play.KunyeGirisStatus.ToString(),
                ["PreviousProductionVersion"] = value.ToString(), ["ConfirmSimilarPlay"] = "true", ["ReturnUrl"] = "/oyunlar"
            };
            if (value)
            {
                var candidateSet = Regex.Match(editHtml, "data-reprise-candidates=\"([A-F0-9]{64})\"").Groups[1].Value;
                check(candidateSet.Length > 0, "Both reprise warnings carry a confirmation value.");
                var warning = WebUtility.HtmlDecode(Regex.Match(editHtml,
                    @"<template data-reprise-warning>(.*?)</template>", RegexOptions.Singleline).Groups[1].Value);
                if (play.Id == nullPlay.Id)
                    check(warning.Contains("yeni aday ekleyemezsiniz") && !warning.Contains("<li>"),
                        "A play without technical candidates explains the restriction without listing deletions.");
                else
                    check(warning.Contains("Edited normal HTTP stage person") && warning.Contains("<li>"),
                        "The warning lists the actual candidate affected by this change.");
                var before = await CandidateSnapshot();
                foreach (var invalidConsent in new[] { "", "outdated" })
                {
                    fields["ConfirmedRepriseCandidateSet"] = invalidConsent;
                    using var blocked = await client.PostAsync(path, new FormUrlEncodedContent(fields));
                    check(blocked.IsSuccessStatusCode && await CandidateSnapshot() == before &&
                        await db.Forms.AsNoTracking().AnyAsync(form => form.Id == play.SourceFormId && !form.PreviousProductionVersion),
                        "Missing or stale consent preserves the candidates and the saved reprise flag.");
                }
                fields["ConfirmedRepriseCandidateSet"] = candidateSet;
            }
            using var response = await client.PostAsync(path, new FormUrlEncodedContent(fields));
            check(response.IsSuccessStatusCode && await db.Forms.AsNoTracking().AnyAsync(form =>
                form.Id == play.SourceFormId && form.PreviousProductionVersion == value),
                "Saving Edit Play persists the requested reprise value to the linked Form.");
            var saved = await db.Plays.AsNoTracking().SingleAsync(item => item.Id == play.Id);
            check(response.RequestMessage?.RequestUri?.AbsolutePath == "/oyunlar/" + saved.Slug,
                "The confirmed save returns directly to the updated play details.");
            return saved;
        }

        async Task<string> Page(Play play)
        {
            using var response = await client.GetAsync("oyunlar/" + play.Slug);
            check(response.IsSuccessStatusCode, "A linked production details page renders successfully over HTTP.");
            return await response.Content.ReadAsStringAsync();
        }
        async Task CheckCastAsync()
        {
            var html = await Page(previousPlay);
            check(html.Contains("value=\"cast\"") && html.Contains("data-can-add-cast=\"true\""),
                "The add form exposes cast mode with an eligible performer.");

            async Task Reject(Play play, int code, Guid selected, string name)
            {
                var before = await CandidateSnapshot();
                using var response = await Add(play, play.Id, code, name, "cast", selected);
                check(response.IsSuccessStatusCode && await CandidateSnapshot() == before,
                    $"Invalid cast request rejected without changing candidates: {name}.");
            }
            await Reject(normalPlay, 1007, technical.Id, "Technical cast");
            await Reject(normalPlay, 1003, performer.Id, "Other play");
            await Reject(previousPlay, 1004, performer.Id, "Other category");
            await Reject(previousPlay, 1003, performer.Id, "Edited HTTP performer");

            using var added = await Add(previousPlay, previousPlay.Id, 1003, "Alternate", "cast", performer.Id);
            var role = db.PlayAwardCategories.AsNoTracking().Where(item => item.PlayId == previousPlay.Id &&
                item.AwardCategoryCode == 1003 && item.RoleCode == performer.RoleCode && item.IsPublished);
            var pair = await role.Where(item => item.IsCurrent).ToListAsync();
            check(added.IsSuccessStatusCode && pair.Count == 2 && pair.All(item => item.IsActive && item.Role == performer.Role) &&
                pair.Any(item => item.Id == performer.Id) && pair.All(item => item.SourceFormCandidateOrder.HasValue) &&
                pair.Select(item => item.SourceFormCandidateOrder).Distinct().Count() == 2,
                "Cast preserves both active players on one role, ignoring the submitted role and allocating a distinct Form slot.");
            var alternate = pair.Single(item => item.Candidate == "Alternate");
            var payload = await db.Forms.AsNoTracking().Where(form => form.Id == previous.Id).Select(form => form.LeadActress).SingleAsync();
            using var json = JsonDocument.Parse(payload!);
            check(json.RootElement.EnumerateArray().Select(item => item.GetProperty("Name").GetString())
                .SequenceEqual(new[] { "Edited HTTP performer", "Alternate" }),
                "Both actors survive reverse synchronization into the same Form.");
            await Reject(previousPlay, 1003, alternate.Id, "Third player");

            using var changed = await Add(previousPlay, previousPlay.Id, 1003, "Next alternate", "change", alternate.Id);
            var after = await role.ToListAsync();
            check(changed.IsSuccessStatusCode && after.Count(item => item.IsCurrent) == 2 &&
                after.Single(item => item.Id == performer.Id).IsCurrent && !after.Single(item => item.Id == alternate.Id).IsCurrent &&
                after.Single(item => item.Candidate == "Next alternate").SourceFormCandidateOrder == alternate.SourceFormCandidateOrder,
                "Role change replaces only the selected member of a cast pair.");
            await Reject(previousPlay, 1003, alternate.Id, "Historical player");
            using var inactive = await Add(previousPlay, previousPlay.Id, 1004, "Inactive actor", active: false);
            var inactiveActor = await db.PlayAwardCategories.AsNoTracking().SingleAsync(item =>
                item.PlayId == previousPlay.Id && item.Candidate == "Inactive actor" && !item.IsActive);
            await Reject(previousPlay, 1004, inactiveActor.Id, "Inactive selection");
            var actor = await db.PlayAwardCategories.AsNoTracking().SingleAsync(item => item.PlayId == previousPlay.Id &&
                item.AwardCategoryCode == 1004 && item.IsPublished && item.IsCurrent && item.IsActive);
            using var standby = await Add(previousPlay, previousPlay.Id, 1004, "Inactive alternate", "cast", actor.Id, false);
            check(standby.IsSuccessStatusCode && await db.PlayAwardCategories.AsNoTracking().AnyAsync(item =>
                item.PlayId == previousPlay.Id && item.RoleCode == actor.RoleCode && item.Candidate == "Inactive alternate" &&
                item.IsPublished && item.IsCurrent && !item.IsActive), "Inactive cast status is preserved.");
            await Reject(previousPlay, 1004, actor.Id, "Third player while alternate inactive");
        }

        Task<HttpResponseMessage> Add(Play routePlay, Guid postedPlayId, int code, string name,
            string mode = "new", Guid? selected = null, bool active = true) => client.PostAsync(
            "oyunlar/" + routePlay.Slug + "/aday-ekle", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["Input.Mode"] = mode, ["Input.PlayId"] = postedPlayId.ToString(),
                ["Input.ReplacedCandidateId"] = selected?.ToString() ?? "",
                ["Input.AwardCategoryCode"] = code.ToString(CultureInfo.InvariantCulture), ["Input.Candidate"] = name,
                ["Input.Role"] = selected.HasValue ? "Ignore this role" : "HTTP role " + code, ["Input.IsActive"] = active.ToString()
            }));
        Task<HttpResponseMessage> Edit(Guid id, string name, string role, Guid forgedParent) => client.PostAsync(
            $"adaylar/{id}/duzenle", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["Id"] = id.ToString(), ["Candidate"] = name, ["Role"] = role,
                ["IsActive"] = "true", ["RemovePhoto"] = "false", ["ConfirmRoleGroupUpdate"] = "false",
                ["PlayId"] = forgedParent.ToString(), ["AwardCategoryCode"] = "1007"
            }));
        async Task<bool> ExcludedFieldsAreNull(Guid id) => await db.Forms.AsNoTracking().AnyAsync(form => form.Id == id &&
            form.Director == null && form.StageDesign == null && form.ClothesDesign == null && form.LightDesign == null &&
            form.StageMusic == null && form.Choreography == null);
        async Task<string> CandidateSnapshot() => JsonSerializer.Serialize(await db.PlayAwardCategories.IgnoreQueryFilters()
            .AsNoTracking().OrderBy(candidate => candidate.Id).Select(candidate => new
            {
                candidate.Id, candidate.PlayId, candidate.Candidate, candidate.AwardCategoryCode, candidate.Role, candidate.RoleCode,
                candidate.IsPublished, candidate.IsActive, candidate.IsCurrent, candidate.UpdatedAt, candidate.UpdatedBy,
                candidate.SourceFormCandidateOrder, candidate.PhotoImageId
            }).ToListAsync());
    }

    private static int[] CategoryChoices(string html) => Regex.Matches(html, @"<button\b[^>]*>", RegexOptions.IgnoreCase)
        .Select(match => match.Value).Where(tag => tag.Contains("data-multi-candidate=", StringComparison.Ordinal))
        .Select(tag => Regex.Match(tag, "data-value=\"(?<code>[0-9]+)\"").Groups["code"].Value)
        .Where(code => code.Length > 0).Select(code => int.Parse(code, CultureInfo.InvariantCulture)).Order().ToArray();

    private static Form FormFixture(string applicationNumber, bool previous, string? director) => new()
    {
        Id = Guid.NewGuid(), ApplicationNumber = applicationNumber, CreatedDate = new DateTime(2098, 4, 1),
        RepertoireName = "Previous HTTP production " + Guid.NewGuid().ToString("N"), TheatreName = "Workflow theatre",
        PremiereDate = new DateOnly(2098, 4, 1), Display = "[]", ApplicantName = "Workflow Applicant", ApplicantRole = "Contact",
        Phone = "5550000000", Email = "previous-http@example.invalid", Director = director,
        PreviousProductionVersion = previous, IsPublished = true, IsActive = true
    };
}
