using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ServiceDesk;

var builder = WebApplication.CreateBuilder(args);
var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var connection = builder.Configuration.GetConnectionString("Desk") ??
    (provider == "Sqlite" ? "Data Source=servicedesk.db" : throw new InvalidOperationException("SQL Server requires ConnectionStrings__Desk"));
builder.Services.AddDbContext<DeskDb>(o => {
    if (provider == "SqlServer") o.UseSqlServer(connection);
    else if (provider == "Sqlite") o.UseSqlite(connection);
    else throw new InvalidOperationException("Unsupported database provider");
});
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o => {
        o.Cookie.Name = "Desk.Session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        o.SlidingExpiration = false;
        o.ExpireTimeSpan = TimeSpan.FromHours(4);
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o => {
    o.HeaderName = "X-CSRF-TOKEN";
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddRateLimiter(o => {
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
var app = builder.Build();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.Use(async (ctx, next) => {
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if (ctx.Request.Path.StartsWithSegments("/api"))
        ctx.Response.Headers["Cache-Control"] = "no-store";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (ctx, next) => {
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method)
        && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method))
    {
        try { await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx); }
        catch (AntiforgeryValidationException) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { error = "缺少有效的防偽驗證。" }); return; }
    }
    await next();
});
using (var scope = app.Services.CreateScope())
    await Seed.Initialize(scope.ServiceProvider.GetRequiredService<DeskDb>(), app.Configuration);

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/csrf", (HttpContext ctx, IAntiforgery antiforgery) =>
    Results.Ok(new { token = antiforgery.GetAndStoreTokens(ctx).RequestToken }));
app.MapPost("/api/login", async (LoginRequest req, DeskDb db, IPasswordHasher<Account> hasher, HttpContext ctx) => {
    if (!Valid(req.Username, 64) || !Valid(req.Password, 128)) return Results.BadRequest(new { error = "請輸入帳號與密碼。" });
    var username = req.Username!.Trim().ToLowerInvariant();
    var account = await db.Accounts.SingleOrDefaultAsync(a => a.Username == username);
    if (account is null || hasher.VerifyHashedPassword(account, account.PasswordHash, req.Password!) == PasswordVerificationResult.Failed)
        return Results.Json(new { error = "帳號或密碼不正確。" }, statusCode: 401);
    var identity = new ClaimsIdentity([
        new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
        new Claim(ClaimTypes.Name, account.DisplayName),
        new Claim(ClaimTypes.Role, account.Role),
        new Claim("department", account.Department)
    ], CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Ok(new { account.Id, account.DisplayName, account.Role, account.Department });
}).RequireRateLimiting("login");

var api = app.MapGroup("/api").RequireAuthorization();
api.MapPost("/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.NoContent(); });
api.MapGet("/me", (ClaimsPrincipal user) => Results.Ok(new { id = UserId(user), displayName = user.Identity!.Name, role = UserRole(user), department = Dept(user) }));
api.MapGet("/assets", async (DeskDb db, ClaimsPrincipal user) => {
    var q = db.Assets.AsNoTracking();
    var department = Dept(user);
    if (!Roles.IsStaff(UserRole(user))) q = q.Where(a => a.Department == department);
    return Results.Ok(await q.OrderBy(x => x.Tag).ToListAsync());
});
api.MapGet("/assets/{id:int}", async (int id, DeskDb db, ClaimsPrincipal user) => {
    var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id);
    if (asset is null || (!Roles.IsStaff(UserRole(user)) && asset.Department != Dept(user))) return Results.NotFound();
    return Results.Ok(asset);
});
api.MapPost("/assets", async (NewAsset req, DeskDb db, ClaimsPrincipal user) => {
    if (UserRole(user) != Roles.Admin) return Results.Forbid();
    if (!Valid(req.Tag, 32) || !Valid(req.Name, 100) || !Valid(req.Department, 80) || !Valid(req.Category, 40))
        return Results.BadRequest(new { error = "請檢查設備欄位長度。" });
    var tag = req.Tag!.Trim().ToUpperInvariant();
    if (await db.Assets.AnyAsync(x => x.Tag == tag)) return Results.Conflict(new { error = "設備編號已存在。" });
    var asset = new Asset { Tag = tag, Name = req.Name!.Trim(), Department = req.Department!.Trim(), Category = req.Category!.Trim() };
    db.Assets.Add(asset);
    try { await db.SaveChangesAsync(); }
    catch (DbUpdateException) { return Results.Conflict(new { error = "設備無法新增，請檢查編號是否重複。" }); }
    return Results.Created($"/api/assets/{asset.Id}", asset);
});
api.MapGet("/staff", async (DeskDb db, ClaimsPrincipal user) => {
    if (!Roles.IsStaff(UserRole(user))) return Results.Forbid();
    return Results.Ok(await db.Accounts.Where(a => a.Role == Roles.Technician || a.Role == Roles.Admin)
        .OrderBy(a => a.DisplayName).Select(a => new { a.Id, a.DisplayName, a.Role }).ToListAsync());
});
api.MapGet("/tickets", async (DeskDb db, ClaimsPrincipal user, TicketStatus? status, string? q, int? page) => {
    var query = Visible(db, user);
    if (status.HasValue) query = query.Where(t => t.Status == status.Value);
    if (!string.IsNullOrWhiteSpace(q)) {
        if (q.Length > 120) return Results.BadRequest(new { error = "搜尋字串過長。" });
        query = query.Where(t => t.Title.Contains(q) || t.Asset.Tag.Contains(q));
    }
    var current = Math.Clamp(page ?? 1, 1, 10000);
    var total = await query.CountAsync();
    var items = await query.OrderByDescending(t => t.UpdatedUtc).ThenByDescending(t => t.Id)
        .Skip((current-1)*20).Take(20)
        .Select(t => new { t.Id, t.Title, t.Status, t.Priority, t.UpdatedUtc, assetTag = t.Asset.Tag,
            requester = t.Requester.DisplayName, assignee = t.Assignee == null ? null : t.Assignee.DisplayName }).ToListAsync();
    return Results.Ok(new { total, page = current, items });
});
api.MapGet("/dashboard", async (DeskDb db, ClaimsPrincipal user) => {
    var q = Visible(db, user);
    var statuses = await q.GroupBy(t => t.Status).Select(g => new { status = g.Key, count = g.Count() }).ToListAsync();
    var urgent = await q.CountAsync(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved && t.Priority == Priority.Critical);
    return Results.Ok(new { total = statuses.Sum(x => x.count), statuses, urgent });
});
api.MapPost("/tickets", async (NewTicket req, DeskDb db, ClaimsPrincipal user) => {
    if (!Valid(req.Title, 120) || !Valid(req.Description, 2000) || !Enum.IsDefined(req.Priority))
        return Results.BadRequest(new { error = "標題、問題描述或優先級不正確。" });
    var asset = await db.Assets.FindAsync(req.AssetId);
    if (asset is null || (!Roles.IsStaff(UserRole(user)) && asset.Department != Dept(user))) return Results.NotFound();
    var now = DateTime.UtcNow;
    var ticket = new Ticket { Title = req.Title!.Trim(), Description = req.Description!.Trim(), AssetId = asset.Id,
        RequesterId = UserId(user), Priority = req.Priority, Status = TicketStatus.Open, CreatedUtc = now, UpdatedUtc = now,
        Events = [new TicketEvent { ActorId = UserId(user), Action = "Created", Detail = "建立工單", CreatedUtc = now }] };
    db.Tickets.Add(ticket);
    await db.SaveChangesAsync();
    return Results.Created($"/api/tickets/{ticket.Id}", new { ticket.Id, ticket.Revision });
});
api.MapGet("/tickets/{id:int}", async (int id, DeskDb db, ClaimsPrincipal user) => {
    var ticket = await Visible(db, user).Where(t => t.Id == id).Select(t => new {
        t.Id, t.Title, t.Description, t.Status, t.Priority, t.CreatedUtc, t.UpdatedUtc, t.Revision, t.RequesterId, t.AssigneeId,
        requester = t.Requester.DisplayName, assignee = t.Assignee == null ? null : t.Assignee.DisplayName,
        asset = new { t.Asset.Tag, t.Asset.Name, t.Asset.Department },
        events = t.Events.OrderBy(e => e.Id).Select(e => new { e.Action, e.Detail, e.CreatedUtc, actor = e.Actor.DisplayName }).ToList()
    }).SingleOrDefaultAsync();
    return ticket is null ? Results.NotFound() : Results.Ok(ticket);
});
api.MapPost("/tickets/{id:int}/transition", async (int id, TransitionRequest req, DeskDb db, ClaimsPrincipal user) => {
    var t = await Visible(db, user).SingleOrDefaultAsync(x => x.Id == id);
    if (t is null) return Results.NotFound();
    if (t.Revision != req.Revision) return Results.Conflict(new { error = "工單已更新，請重新載入。" });
    var role = UserRole(user); var actor = UserId(user);
    if (!Workflow.CanTransition(t.Status, req.Status, role, t.RequesterId == actor, t.AssigneeId == actor))
        return Results.BadRequest(new { error = "不允許此狀態變更。" });
    if ((req.Status == TicketStatus.Resolved || req.Status == TicketStatus.InProgress && t.Status == TicketStatus.Resolved) && !Valid(req.Note, 2000))
        return Results.BadRequest(new { error = "請填寫處理或重開原因。" });
    if (req.Note?.Length > 2000) return Results.BadRequest();
    var from = t.Status;
    var detail = $"{from} → {req.Status}";
    if (req.Status == TicketStatus.Assigned) {
        var assignee = await db.Accounts.SingleOrDefaultAsync(a => a.Id == req.AssigneeId && (a.Role == Roles.Technician || a.Role == Roles.Admin));
        if (assignee is null) return Results.BadRequest(new { error = "請指定有效資訊人員。" });
        t.AssigneeId = assignee.Id;
        detail += $"｜指派：{assignee.DisplayName}";
    }
    if (!string.IsNullOrWhiteSpace(req.Note)) detail += $"｜{req.Note.Trim()}";
    if (detail.Length > 2000) return Results.BadRequest(new { error = "處理紀錄過長。" });
    t.Status = req.Status; t.Revision = Guid.NewGuid(); t.UpdatedUtc = DateTime.UtcNow;
    db.TicketEvents.Add(new TicketEvent { TicketId = id, ActorId = actor, Action = "Transition", Detail = detail, CreatedUtc = t.UpdatedUtc });
    return await SaveVersion(db, t);
});
api.MapPost("/tickets/{id:int}/comments", async (int id, CommentRequest req, DeskDb db, ClaimsPrincipal user) => {
    var t = await Visible(db, user).SingleOrDefaultAsync(x => x.Id == id);
    if (t is null) return Results.NotFound();
    if (t.Revision != req.Revision) return Results.Conflict(new { error = "工單已更新，請重新載入。" });
    if (t.Status == TicketStatus.Closed || !Valid(req.Text, 2000)) return Results.BadRequest(new { error = "工單已結案或留言無效。" });
    t.Revision = Guid.NewGuid(); t.UpdatedUtc = DateTime.UtcNow;
    db.TicketEvents.Add(new TicketEvent { TicketId = id, ActorId = UserId(user), Action = "Comment", Detail = req.Text!.Trim(), CreatedUtc = t.UpdatedUtc });
    return await SaveVersion(db, t);
});
app.Run();

static bool Valid(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max;
static int UserId(ClaimsPrincipal u) => int.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier)!);
static string UserRole(ClaimsPrincipal u) => u.FindFirstValue(ClaimTypes.Role)!;
static string Dept(ClaimsPrincipal u) => u.FindFirstValue("department")!;
static IQueryable<Ticket> Visible(DeskDb db, ClaimsPrincipal u) {
    var id = UserId(u);
    return Roles.IsStaff(UserRole(u)) ? db.Tickets : db.Tickets.Where(t => t.RequesterId == id);
}
static async Task<IResult> SaveVersion(DeskDb db, Ticket t) {
    try { await db.SaveChangesAsync(); return Results.Ok(new { t.Revision, t.Status }); }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "工單已被其他人更新，請重新載入。" }); }
}

