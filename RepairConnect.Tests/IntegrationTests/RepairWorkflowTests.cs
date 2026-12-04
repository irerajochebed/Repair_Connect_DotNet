using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.Enums;

namespace RepairConnect.Tests.IntegrationTests;

public sealed class RepairWorkflowTests
{
    [Fact]
    public async Task ClientTracksTechniciansJobThroughCompletion()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
        var service = new ServiceCategory { Name = "Refrigeration", IsActive = true };
        var technician = await db.Users.SingleAsync(u => u.DisplayName == "technician");
        technician.Roles |= UserRoles.Client;
        db.TechnicianCategories.Add(new TechnicianCategory
        {
            Category = service,
            Technician = new TechnicianProfile { User = technician, Specialization = "Cooling", Status = VerificationStatus.Approved }
        });
        await db.SaveChangesAsync();

        using var owner = factory.CreateClient();
        using var worker = factory.CreateClient();
        Assert.Contains("Refrigeration", await owner.GetStringAsync("/api/categories"));
        await Login(owner, "client");
        await Login(worker, "technician");

        var created = await owner.PostAsJsonAsync("/api/repair-requests", new {
            categoryId = service.Id, title = "Fridge stopped cooling", description = "Fan still runs",
            serviceLocation = "Kigali", urgency = "High"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var path = $"/api/repair-requests/{id}";
        Assert.Contains("Fridge stopped cooling", await worker.GetStringAsync("/api/repair-requests/board"));
        var schedule = new { proposedDate = DateOnly.FromDateTime(DateTime.Today.AddDays(2)) };
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(path + "/applications", schedule)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await worker.PostAsJsonAsync(path + "/applications", schedule)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await worker.PostAsJsonAsync(path + "/applications", schedule)).StatusCode);
        Assert.Empty(await worker.GetFromJsonAsync<JsonElement[]>("/api/repair-requests/jobs") ?? []);
        Assert.Equal(HttpStatusCode.Conflict, (await worker.PostAsync(path + "/start", null)).StatusCode);
        var selection = path + $"/applications/{technician.Id}/select";
        Assert.Equal(HttpStatusCode.Conflict, (await worker.PostAsync(selection, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync(selection, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsync(selection, null)).StatusCode);
        Assert.Contains("Accepted", await owner.GetStringAsync("/api/repair-requests/mine"));
        Assert.Equal(HttpStatusCode.Conflict, (await worker.PostAsync(path + "/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await worker.PostAsync(path + "/start", null)).StatusCode);
        Assert.Contains("InProgress", await owner.GetStringAsync("/api/repair-requests/mine"));
        Assert.Equal(HttpStatusCode.NoContent, (await worker.PostAsync(path + "/complete", null)).StatusCode);
        Assert.Contains("Completed", await owner.GetStringAsync("/api/repair-requests/mine"));
    }

    [Fact]
    public async Task OwnerComparesTwoApplicantsAndChoosesTheSecond()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
        var category = new ServiceCategory { Name = "Carpentry", IsActive = true };
        var first = await db.Users.SingleAsync(u => u.DisplayName == "technician");
        var second = await db.Users.SingleAsync(u => u.DisplayName == "otheradmin");
        second.Roles = UserRoles.Technician | UserRoles.Client;
        foreach (var user in new[] { first, second })
        {
            db.TechnicianCategories.Add(new TechnicianCategory {
                Category = category,
                Technician = new TechnicianProfile { User = user, Specialization = "Cabinet repairs",
                    YearsOfExperience = user == first ? 2 : 8, Bio = "Solid wood restoration", Status = VerificationStatus.Approved }
            });
        }
        await db.SaveChangesAsync();

        using var owner = factory.CreateClient();
        using var firstTech = factory.CreateClient();
        using var secondTech = factory.CreateClient();
        await Login(owner, "client");
        await Login(firstTech, first.DisplayName);
        await Login(secondTech, second.DisplayName);
        var posted = await owner.PostAsJsonAsync("/api/repair-requests", new {
            categoryId = category.Id, title = "Cabinet door", description = "Broken hinge", serviceLocation = "Kigali", urgency = "Medium"
        });
        posted.EnsureSuccessStatusCode();
        var id = (await posted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var path = $"/api/repair-requests/{id}";
        (await firstTech.PostAsJsonAsync(path + "/applications", new { })).EnsureSuccessStatusCode();
        (await secondTech.PostAsJsonAsync(path + "/applications", new { message = "I can replace the hinge." })).EnsureSuccessStatusCode();
        var open = Assert.Single((await owner.GetFromJsonAsync<JsonElement[]>("/api/repair-requests/mine"))!);
        Assert.Equal("Open", open.GetProperty("status").GetString());
        var applicants = open.GetProperty("applicants").EnumerateArray().ToArray();
        Assert.Equal(2, applicants.Length);
        var profile = applicants.Single(p => p.GetProperty("technicianId").GetInt32() == second.Id);
        Assert.Equal(8, profile.GetProperty("yearsOfExperience").GetInt32());
        Assert.Equal("Solid wood restoration", profile.GetProperty("bio").GetString());
        Assert.Equal("I can replace the hinge.", profile.GetProperty("message").GetString());
        Assert.Empty((await secondTech.GetFromJsonAsync<JsonElement[]>("/api/repair-requests/mine"))!);
        var board = await firstTech.GetFromJsonAsync<JsonElement>("/api/repair-requests/board");
        Assert.True(board.GetProperty("openRepairs")[0].GetProperty("hasApplied").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync(path + "/applications/999999/select", null)).StatusCode);
        (await owner.PostAsync(path + $"/applications/{second.Id}/select", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsync(path + $"/applications/{first.Id}/select", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await firstTech.PostAsync(path + "/start", null)).StatusCode);
        Assert.Empty((await firstTech.GetFromJsonAsync<JsonElement[]>("/api/repair-requests/jobs"))!);
        var job = Assert.Single((await secondTech.GetFromJsonAsync<JsonElement[]>("/api/repair-requests/jobs"))!);
        Assert.Equal(id, job.GetProperty("repairRequestId").GetInt32());
        Assert.Contains("Repair filled", await firstTech.GetStringAsync("/api/notifications"));
        Assert.Contains("Selected for a repair", await secondTech.GetStringAsync("/api/notifications"));
    }

    [Fact]
    public async Task MultipleServicesCreateOneRequestPerDistinctActiveCategory()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
        var categories = new[] { new ServiceCategory { Name = "Doors", IsActive = true },
            new ServiceCategory { Name = "Windows", IsActive = true } };
        db.ServiceCategories.AddRange(categories);
        await db.SaveChangesAsync();
        using var client = factory.CreateClient();
        await Login(client, "client");
        Task<HttpResponseMessage> Submit(params int[] ids) => client.PostAsJsonAsync("/api/repair-requests",
            new { categoryIds = ids, title = "Frame repair", description = "Damaged frames", serviceLocation = "Kigali", urgency = "Medium" });
        var first = categories[0].Id;
        var second = categories[1].Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await Submit(first, -1)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Submit(first, second, first)).StatusCode);
        Assert.Equal(new[] { first, second }, await db.RepairRequests.Where(r => r.Title == "Frame repair")
            .OrderBy(r => r.CategoryId).Select(r => r.CategoryId).ToArrayAsync());
    }

    [Fact]
    public async Task RepairRequest_RejectsPastPreferredDate()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
        var category = new ServiceCategory { Name = "Roofing", IsActive = true };
        db.ServiceCategories.Add(category);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        await Login(client, "client");

        var pastDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-1));
        var badRes = await client.PostAsJsonAsync("/api/repair-requests", new {
            categoryId = category.Id, title = "Roof leak", description = "Leak in roof",
            serviceLocation = "Kigali", urgency = "High", preferredDate = pastDate.ToString("yyyy-MM-dd")
        });
        Assert.Equal(HttpStatusCode.BadRequest, badRes.StatusCode);

        var futureDate = DateOnly.FromDateTime(DateTime.Today.AddDays(2));
        var goodRes = await client.PostAsJsonAsync("/api/repair-requests", new {
            categoryId = category.Id, title = "Roof leak", description = "Leak in roof",
            serviceLocation = "Kigali", urgency = "High", preferredDate = futureDate.ToString("yyyy-MM-dd")
        });
        Assert.Equal(HttpStatusCode.Created, goodRes.StatusCode);
    }

    [Fact]
    public async Task RepairRequest_OptionalImageUpload_SavesAndServesAuthorizedImage()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
        var category = new ServiceCategory { Name = "Electronics", IsActive = true };
        db.ServiceCategories.Add(category);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await Login(client, "client");

        var pngBytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13 };
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(category.Id.ToString()), "categoryIds");
        form.Add(new StringContent("Broken TV screen"), "title");
        form.Add(new StringContent("Vertical lines on display"), "description");
        form.Add(new StringContent("Kigali, Remera"), "serviceLocation");
        form.Add(new StringContent("Medium"), "urgency");
        var imgContent = new ByteArrayContent(pngBytes);
        imgContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(imgContent, "image", "tv.png");

        var createRes = await client.PostAsync("/api/repair-requests", form);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var id = (await createRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        // Owner can view image
        var ownerImg = await client.GetAsync($"/api/repair-requests/{id}/image");
        Assert.Equal(HttpStatusCode.OK, ownerImg.StatusCode);
        Assert.Equal("image/png", ownerImg.Content.Headers.ContentType?.MediaType);

        // Anonymous cannot view image
        using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/repair-requests/{id}/image")).StatusCode);

        // Technician can view image
        using var tech = factory.CreateClient();
        await Login(tech, "technician");
        Assert.Equal(HttpStatusCode.OK, (await tech.GetAsync($"/api/repair-requests/{id}/image")).StatusCode);
    }

    [Fact]
    public async Task TechnicianInvitationAndApplication_NotifyAndSupportNotificationsManagement()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
        var service = new ServiceCategory { Name = "Appliance Care", IsActive = true };
        var tech = await db.Users.SingleAsync(u => u.DisplayName == "technician");
        tech.Roles |= UserRoles.Client;
        db.TechnicianCategories.Add(new TechnicianCategory
        {
            Category = service,
            Technician = new TechnicianProfile { User = tech, Specialization = "Appliances", Status = VerificationStatus.Approved }
        });
        await db.SaveChangesAsync();

        using var owner = factory.CreateClient();
        using var worker = factory.CreateClient();
        await Login(owner, "client");
        await Login(worker, "technician");

        var created = await owner.PostAsJsonAsync("/api/repair-requests", new {
            categoryId = service.Id, title = "Washer leak", description = "Water leaks during spin",
            serviceLocation = "Kigali", urgency = "High"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        // Technician can decline with a note while leaving request Open
        var declineRes = await worker.PostAsJsonAsync($"/api/repair-requests/{id}/decline", new { note = "Out of area today" });
        Assert.Equal(HttpStatusCode.NoContent, declineRes.StatusCode);
        Assert.Equal(RepairRequestStatus.Open, (await db.RepairRequests.AsNoTracking().SingleAsync(r => r.Id == id)).Status);

        // The same technician can apply for a different request.
        var second = await owner.PostAsJsonAsync("/api/repair-requests", new {
            categoryId = service.Id, title = "Washer repair", description = "Loose pump",
            serviceLocation = "Kigali", urgency = "Medium"
        });
        second.EnsureSuccessStatusCode();
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var response = await worker.PostAsJsonAsync($"/api/repair-requests/{secondId}/applications", new { message = "I can come at 10am" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // Client sees notification via API and can mark read + delete
        var notes = await owner.GetFromJsonAsync<List<JsonElement>>("/api/notifications");
        Assert.NotNull(notes);
        var applicantNote = notes.Single(n => n.GetProperty("title").GetString() == "New repair applicant");
        Assert.EndsWith($"#request-{secondId}", applicantNote.GetProperty("link").GetString());
        var noteId = applicantNote.GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsync("/api/notifications/read-all", null)).StatusCode);
        var afterRead = await owner.GetFromJsonAsync<List<JsonElement>>("/api/notifications");
        Assert.All(afterRead!, n => Assert.True(n.GetProperty("isRead").GetBoolean()));

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/notifications/{noteId}")).StatusCode);
        var afterDelete = await owner.GetFromJsonAsync<List<JsonElement>>("/api/notifications");
        Assert.DoesNotContain(afterDelete!, n => n.GetProperty("id").GetInt32() == noteId);
    }

    [Fact]
    public async Task Admin_ViewsPostedRepairs_ChecksMatchingAvailableTechnicians_AndAssigns()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();

        var plumbing = new ServiceCategory { Name = "Plumbing", IsActive = true };
        var electrical = new ServiceCategory { Name = "Electrical", IsActive = true };
        db.ServiceCategories.AddRange(plumbing, electrical);

        var techFree = await db.Users.SingleAsync(u => u.DisplayName == "technician");
        var techBusy = new ApplicationUser
        {
            DisplayName = "Busy Plumber",
            Email = "busyplumber@tests.invalid",
            PasswordHash = "hash",
            Roles = UserRoles.Client | UserRoles.Technician,
            Status = UserStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
        var techOtherSkill = new ApplicationUser
        {
            DisplayName = "Electrician Pro",
            Email = "electrician@tests.invalid",
            PasswordHash = "hash",
            Roles = UserRoles.Client | UserRoles.Technician,
            Status = UserStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.AddRange(techBusy, techOtherSkill);
        await db.SaveChangesAsync();

        var freeProfile = new TechnicianProfile { UserId = techFree.Id, Specialization = "Plumbing", Status = VerificationStatus.Approved, AvailabilityStatus = AvailabilityStatus.Available };
        var busyProfile = new TechnicianProfile { UserId = techBusy.Id, Specialization = "Plumbing", Status = VerificationStatus.Approved, AvailabilityStatus = AvailabilityStatus.Available };
        var otherProfile = new TechnicianProfile { UserId = techOtherSkill.Id, Specialization = "Electrical", Status = VerificationStatus.Approved, AvailabilityStatus = AvailabilityStatus.Available };
        db.TechnicianProfiles.AddRange(freeProfile, busyProfile, otherProfile);
        db.TechnicianCategories.AddRange(
            new TechnicianCategory { TechnicianUserId = techFree.Id, Category = plumbing },
            new TechnicianCategory { TechnicianUserId = techBusy.Id, Category = plumbing },
            new TechnicianCategory { TechnicianUserId = techOtherSkill.Id, Category = electrical }
        );

        var targetDate = DateOnly.FromDateTime(DateTime.Today.AddDays(5));
        var clientUser = await db.Users.SingleAsync(u => u.DisplayName == "client");
        var conflictReq = new RepairRequest
        {
            ClientUserId = clientUser.Id,
            Category = plumbing,
            Title = "Existing booked job",
            Description = "Existing job",
            ServiceLocation = "Kigali",
            PreferredDate = targetDate,
            Status = RepairRequestStatus.Booked
        };
        db.RepairRequests.Add(conflictReq);
        await db.SaveChangesAsync();

        db.Bookings.Add(new Booking
        {
            RepairRequestId = conflictReq.Id,
            TechnicianUserId = techBusy.Id,
            Status = BookingStatus.Accepted,
            ScheduledDate = targetDate.ToDateTime(TimeOnly.MinValue)
        });
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        using var admin = factory.CreateClient();
        using var worker = factory.CreateClient();
        await Login(client, "client");
        await Login(admin, "admin");
        await Login(worker, "technician");

        var createRes = await client.PostAsJsonAsync("/api/repair-requests", new {
            categoryId = plumbing.Id, title = "Pipe burst", description = "Main pipe leaking",
            serviceLocation = "Kigali, Kicukiro", urgency = "High", preferredDate = targetDate.ToString("yyyy-MM-dd")
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var repairId = (await createRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        // Admin sees the open repair
        var listJson = await admin.GetFromJsonAsync<JsonElement>("/api/admin/repairs?status=Open");
        var listItems = listJson.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(listItems, r => r.GetProperty("id").GetInt32() == repairId);

        // Admin inspects matching technicians for suggested date
        var detailJson = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/repairs/{repairId}");
        var matches = detailJson.GetProperty("matchingTechnicians").EnumerateArray().ToList();
        var freeMatch = matches.Single(m => m.GetProperty("userId").GetInt32() == techFree.Id);
        var busyMatch = matches.Single(m => m.GetProperty("userId").GetInt32() == techBusy.Id);
        var otherMatch = matches.Single(m => m.GetProperty("userId").GetInt32() == techOtherSkill.Id);

        Assert.True(freeMatch.GetProperty("matchesSkill").GetBoolean());
        Assert.False(freeMatch.GetProperty("hasDateConflict").GetBoolean());
        Assert.True(freeMatch.GetProperty("isRecommended").GetBoolean());

        Assert.True(busyMatch.GetProperty("matchesSkill").GetBoolean());
        Assert.True(busyMatch.GetProperty("hasDateConflict").GetBoolean());
        Assert.False(busyMatch.GetProperty("isRecommended").GetBoolean());

        Assert.False(otherMatch.GetProperty("matchesSkill").GetBoolean());

        // Admin assigns the available matching technician
        var assignRes = await admin.PostAsJsonAsync($"/api/admin/repairs/{repairId}/assign", new {
            technicianUserId = techFree.Id, note = "Client requested urgent morning visit"
        });
        Assert.Equal(HttpStatusCode.NoContent, assignRes.StatusCode);

        // Technician sees assignment notification and assignment on board API, and can apply to the client
        var techBoard = await worker.GetFromJsonAsync<JsonElement>("/api/repair-requests/board");
        var pending = techBoard.GetProperty("pendingAssignments").EnumerateArray().ToList();
        Assert.Contains(pending, p => p.GetProperty("id").GetInt32() == repairId && p.GetProperty("title").GetString() == "Pipe burst");

        var techNotes = await worker.GetFromJsonAsync<List<JsonElement>>("/api/notifications");
        Assert.Contains(techNotes!, n => n.GetProperty("title").GetString() == "Repair Assignment Request");

        Assert.Equal(HttpStatusCode.Conflict, (await worker.PostAsJsonAsync($"/api/repair-requests/{repairId}/accept", new { })).StatusCode);
        var application = await worker.PostAsJsonAsync($"/api/repair-requests/{repairId}/applications", new { });
        Assert.Equal(HttpStatusCode.NoContent, application.StatusCode);
        Assert.Equal(RepairRequestStatus.Open, await db.RepairRequests.Where(r => r.Id == repairId).Select(r => r.Status).SingleAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/repair-requests/{repairId}/applications/{techFree.Id}/select", null)).StatusCode);
        Assert.Equal(1, await db.Bookings.CountAsync(b => b.RepairRequestId == repairId && b.Status == BookingStatus.Accepted));
    }

    [Fact]
    public async Task ClientSelectsTechnicianByServiceDateTime_TechConfirms_WorkLocksOtherJobs_ClientReviews_AdminTracksAll()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();

        var electrical = new ServiceCategory { Name = "Electrical Systems", IsActive = true };
        db.ServiceCategories.Add(electrical);

        var tech1 = await db.Users.SingleAsync(u => u.DisplayName == "technician");
        tech1.Roles |= UserRoles.Client;
        var tech2 = new ApplicationUser
        {
            DisplayName = "Second Electrician",
            Email = "tech2@tests.invalid",
            PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<ApplicationUser>().HashPassword(null!, ApiTestFactory.TestPassword),
            Roles = UserRoles.Client | UserRoles.Technician,
            Status = UserStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(tech2);
        await db.SaveChangesAsync();

        db.TechnicianProfiles.AddRange(
            new TechnicianProfile { UserId = tech1.Id, Specialization = "Home Wiring", Address = "Kigali, Gasabo", YearsOfExperience = 6, Status = VerificationStatus.Approved, AvailabilityStatus = AvailabilityStatus.Available },
            new TechnicianProfile { UserId = tech2.Id, Specialization = "Solar & Power", Address = "Kigali, Nyarugenge", YearsOfExperience = 4, Status = VerificationStatus.Approved, AvailabilityStatus = AvailabilityStatus.Available }
        );
        db.TechnicianCategories.AddRange(
            new TechnicianCategory { TechnicianUserId = tech1.Id, Category = electrical },
            new TechnicianCategory { TechnicianUserId = tech2.Id, Category = electrical }
        );
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        using var worker1 = factory.CreateClient();
        using var admin = factory.CreateClient();
        await Login(client, "client");
        await Login(worker1, "technician");
        await Login(admin, "admin");

        // Technician uploads a profile photo
        var pngBytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13 };
        using (var photoForm = new MultipartFormDataContent())
        {
            var img = new ByteArrayContent(pngBytes);
            img.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            photoForm.Add(img, "photo", "avatar.png");
            Assert.Equal(HttpStatusCode.OK, (await worker1.PostAsync("/api/technician-application/photo", photoForm)).StatusCode);
        }

        var chosenDate = DateOnly.FromDateTime(DateTime.Today.AddDays(3));
        var chosenTime = "14:00";

        // Client sees available technicians matching service, date, and time with profile photo & location
        var available = await client.GetFromJsonAsync<List<JsonElement>>(
            $"/api/technicians/available?categoryIds={electrical.Id}&date={chosenDate:yyyy-MM-dd}&time={chosenTime}");
        Assert.NotNull(available);
        Assert.Equal(2, available.Count);
        var t1Option = available.Single(t => t.GetProperty("userId").GetInt32() == tech1.Id);
        Assert.Equal("Kigali, Gasabo", t1Option.GetProperty("location").GetString());
        Assert.Equal($"/api/technicians/{tech1.Id}/photo", t1Option.GetProperty("profilePhotoUrl").GetString());
        Assert.True(t1Option.GetProperty("isAvailableForSlot").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/technicians/{tech1.Id}/photo")).StatusCode);

        // Client posts 2 requests: first selects tech1 explicitly, second stays open
        var req1Res = await client.PostAsJsonAsync("/api/repair-requests", new
        {
            categoryId = electrical.Id,
            title = "Fix kitchen breaker",
            description = "Breaker trips frequently",
            serviceLocation = "Kigali, Gasabo",
            urgency = "High",
            preferredDate = chosenDate.ToString("yyyy-MM-dd"),
            preferredTime = chosenTime,
            selectedTechnicianUserId = tech1.Id
        });
        Assert.Equal(HttpStatusCode.Created, req1Res.StatusCode);
        var req1Id = (await req1Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var req2Res = await client.PostAsJsonAsync("/api/repair-requests", new
        {
            categoryId = electrical.Id,
            title = "Install porch light",
            description = "Outdoor fixture installation",
            serviceLocation = "Kigali, Gasabo",
            urgency = "Low",
            preferredDate = DateOnly.FromDateTime(DateTime.Today.AddDays(4)).ToString("yyyy-MM-dd")
        });
        Assert.Equal(HttpStatusCode.Created, req2Res.StatusCode);
        var req2Id = (await req2Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        // Tech1 sees req1 awaiting confirmation & confirms availability
        var board = await worker1.GetFromJsonAsync<JsonElement>("/api/repair-requests/board");
        Assert.Contains(board.GetProperty("pendingAssignments").EnumerateArray(), p => p.GetProperty("id").GetInt32() == req1Id);
        Assert.True(board.GetProperty("pendingAssignments")[0].GetProperty("isClientSelected").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await worker1.PostAsJsonAsync($"/api/repair-requests/{req2Id}/accept", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await worker1.PostAsJsonAsync($"/api/repair-requests/{req1Id}/accept", new { })).StatusCode);
        Assert.Equal(chosenDate.ToDateTime(new TimeOnly(14, 0)), await db.Bookings.Where(b => b.RepairRequestId == req1Id).Select(b => b.ScheduledDate).SingleAsync());

        // Tech1 starts working on req1 -> cannot accept req2 while InProgress!
        Assert.Equal(HttpStatusCode.NoContent, (await worker1.PostAsync($"/api/repair-requests/{req1Id}/start", null)).StatusCode);
        var blockedAccept = await worker1.PostAsJsonAsync($"/api/repair-requests/{req2Id}/accept", new { });
        Assert.Equal(HttpStatusCode.Conflict, blockedAccept.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await worker1.PostAsJsonAsync($"/api/repair-requests/{req2Id}/applications", new { })).StatusCode);

        // While Tech1 is working, clients see Tech1 as Busy/Unavailable
        var availableWhileWorking = await client.GetFromJsonAsync<List<JsonElement>>(
            $"/api/technicians/available?categoryIds={electrical.Id}");
        var t1Busy = availableWhileWorking!.Single(t => t.GetProperty("userId").GetInt32() == tech1.Id);
        Assert.False(t1Busy.GetProperty("isAvailableForSlot").GetBoolean());

        // Tech1 completes req1 -> Client submits feedback
        Assert.Equal(HttpStatusCode.NoContent, (await worker1.PostAsync($"/api/repair-requests/{req1Id}/complete", null)).StatusCode);
        var reviewRes = await client.PostAsJsonAsync($"/api/repair-requests/{req1Id}/review", new { rating = 5, comment = "Fast and professional!" });
        Assert.Equal(HttpStatusCode.OK, reviewRes.StatusCode);

        // Admin checks full lifecycle from client posted up to client feedback
        var adminDetail = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/repairs/{req1Id}");
        Assert.Equal("Completed & Reviewed", adminDetail.GetProperty("lifecycleStage").GetString());
        Assert.Equal(5, adminDetail.GetProperty("review").GetProperty("rating").GetInt32());
        Assert.Equal("Fast and professional!", adminDetail.GetProperty("review").GetProperty("comment").GetString());
        var steps = adminDetail.GetProperty("lifecycleTimeline").EnumerateArray().ToList();
        Assert.Equal(6, steps.Count);
        Assert.All(steps, s => Assert.True(s.GetProperty("isDone").GetBoolean()));
    }

    private static async Task Login(HttpClient client, string name)
    {
        async Task SetToken()
        {
            var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
        }

        await SetToken();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = name + "@tests.invalid", password = ApiTestFactory.TestPassword });
        response.EnsureSuccessStatusCode();
        await SetToken();
    }
}
