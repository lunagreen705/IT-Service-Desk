using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace ServiceDesk;

public static class Seed
{
    public static async Task Initialize(DeskDb db, IConfiguration config)
    {
        // This portfolio uses EnsureCreated exclusively for a new dedicated database.
        // Never initialize or point this application at an existing enterprise database.
        if (!config.GetValue<bool>("Demo:Initialize"))
            return;
        var password = config["Demo:Password"] ?? "";
        if (password.Length < 12 || password.Length > 128)
            throw new InvalidOperationException("Demo__Password must contain 12–128 characters.");
        await db.Database.EnsureCreatedAsync();
        if (await db.Accounts.AnyAsync()) return;
        var accounts = new Account[] {
            new() { Username = "employee", DisplayName = "林怡君", Department = "行政部", Role = Roles.Employee },
            new() { Username = "employee2", DisplayName = "陳志明", Department = "財務部", Role = Roles.Employee },
            new() { Username = "tech", DisplayName = "王工程師", Department = "資訊部", Role = Roles.Technician },
            new() { Username = "admin", DisplayName = "資訊主管", Department = "資訊部", Role = Roles.Admin }
        };
        var hasher = new PasswordHasher<Account>();
        foreach (var account in accounts)
            account.PasswordHash = hasher.HashPassword(account, password);
        db.Accounts.AddRange(accounts);
        db.Assets.AddRange(
            new Asset { Tag = "PC-001", Name = "行政部電腦", Department = "行政部", Category = "電腦" },
            new Asset { Tag = "PR-001", Name = "行政部印表機", Department = "行政部", Category = "印表機" },
            new Asset { Tag = "PC-002", Name = "財務部電腦", Department = "財務部", Category = "電腦" },
            new Asset { Tag = "SW-001", Name = "辦公室交換器", Department = "資訊部", Category = "網路設備" });
        await db.SaveChangesAsync();
        var asset = await db.Assets.SingleAsync(x => x.Tag == "PR-001");
        var now = DateTime.UtcNow;
        db.Tickets.Add(new Ticket {
            Title = "印表機無法列印", Description = "示範工單：電腦可辨識印表機，但列印工作停在佇列中。",
            RequesterId = accounts[0].Id, AssetId = asset.Id, Priority = Priority.Normal,
            CreatedUtc = now, UpdatedUtc = now, Status = TicketStatus.Open,
            Events = [new TicketEvent { ActorId = accounts[0].Id, Action = "Created", Detail = "建立示範工單", CreatedUtc = now }]
        });
        await db.SaveChangesAsync();
    }
}
