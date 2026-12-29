using Microsoft.EntityFrameworkCore;

namespace ServiceDesk;

public static class Roles
{
    public const string Employee = "Employee", Technician = "Technician", Admin = "Admin";
    public static bool IsStaff(string role) => role is Technician or Admin;
}
public enum TicketStatus { Open, Assigned, InProgress, Resolved, Closed }
public enum Priority { Low, Normal, High, Critical }

public sealed class Account
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Department { get; set; } = "";
    public string Role { get; set; } = "";
    public string PasswordHash { get; set; } = "";
}
public sealed class Asset
{
    public int Id { get; set; }
    public string Tag { get; set; } = "";
    public string Name { get; set; } = "";
    public string Department { get; set; } = "";
    public string Category { get; set; } = "";
}
public sealed class Ticket
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public Priority Priority { get; set; }
    public TicketStatus Status { get; set; }
    public int RequesterId { get; set; }
    public Account Requester { get; set; } = null!;
    public int? AssigneeId { get; set; }
    public Account? Assignee { get; set; }
    public int AssetId { get; set; }
    public Asset Asset { get; set; } = null!;
    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public List<TicketEvent> Events { get; set; } = [];
}
public sealed class TicketEvent
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
    public int ActorId { get; set; }
    public Account Actor { get; set; } = null!;
    public string Action { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
}
public sealed class DeskDb(DbContextOptions<DeskDb> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Account>().HasIndex(x => x.Username).IsUnique();
        b.Entity<Account>().Property(x => x.Username).HasMaxLength(64);
        b.Entity<Account>().Property(x => x.DisplayName).HasMaxLength(80);
        b.Entity<Account>().Property(x => x.Department).HasMaxLength(80);
        b.Entity<Account>().Property(x => x.Role).HasMaxLength(20);
        b.Entity<Account>().Property(x => x.PasswordHash).HasMaxLength(500);
        b.Entity<Asset>().HasIndex(x => x.Tag).IsUnique();
        b.Entity<Asset>().Property(x => x.Tag).HasMaxLength(32);
        b.Entity<Asset>().Property(x => x.Name).HasMaxLength(100);
        b.Entity<Asset>().Property(x => x.Category).HasMaxLength(40);
        b.Entity<Asset>().Property(x => x.Department).HasMaxLength(80);
        b.Entity<Ticket>().Property(x => x.Title).HasMaxLength(120);
        b.Entity<Ticket>().Property(x => x.Description).HasMaxLength(2000);
        b.Entity<Ticket>().Property(x => x.Revision).IsConcurrencyToken();
        b.Entity<Ticket>().HasIndex(x => new { x.RequesterId, x.Status });
        b.Entity<Ticket>().HasIndex(x => new { x.Status, x.UpdatedUtc });
        b.Entity<Ticket>().HasOne(x => x.Requester).WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Ticket>().HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Ticket>().HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TicketEvent>().Property(x => x.Action).HasMaxLength(40);
        b.Entity<TicketEvent>().Property(x => x.Detail).HasMaxLength(2000);
        b.Entity<TicketEvent>().HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public record LoginRequest(string? Username, string? Password);
public record NewTicket(string? Title, string? Description, int AssetId, Priority Priority);
public record NewAsset(string? Tag, string? Name, string? Department, string? Category);
public record TransitionRequest(TicketStatus Status, Guid Revision, int? AssigneeId, string? Note);
public record CommentRequest(Guid Revision, string? Text);

public static class Workflow
{
    public static bool CanTransition(TicketStatus from, TicketStatus to, string role, bool owner, bool assignedToActor)
    {
        if (from == TicketStatus.Resolved && to == TicketStatus.Closed)
            return owner || role == Roles.Admin;
        if (!Roles.IsStaff(role)) return false;
        if (from == TicketStatus.Open && to == TicketStatus.Assigned) return true;
        if (!assignedToActor && role != Roles.Admin) return false;
        return (from, to) is (TicketStatus.Assigned, TicketStatus.InProgress)
            or (TicketStatus.InProgress, TicketStatus.Resolved)
            or (TicketStatus.Resolved, TicketStatus.InProgress);
    }
}
