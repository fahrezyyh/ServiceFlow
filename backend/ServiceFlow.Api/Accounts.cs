using System.ComponentModel.DataAnnotations;
using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ServiceFlow.Application;
using ServiceFlow.Domain;
using ServiceFlow.Infrastructure;

public sealed record LoginInput([Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(256)] string Password);
public sealed record RegisterInput([Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(120)] string DisplayName, [Required, StringLength(256, MinimumLength = 12)] string Password,
    [Required, StringLength(40)] string Role);
public sealed record UpdateUser([Required, StringLength(40)] string Role, bool Active);
public sealed record LoginResult(string AccessToken, DateTimeOffset ExpiresAt, Person User);

public sealed partial class Accounts(UserManager<User> users, RoleManager<IdentityRole> roles, SignInManager<User> signIn,
    ServiceFlowDb db, IPeople people, Operations operations, TimeProvider clock, SymmetricSecurityKey key, IConfiguration config)
{
    public const string Issuer = "ServiceFlow";
    public const string Audience = "ServiceFlow.Web";

    public async Task<LoginResult?> Login(LoginInput input)
    {
        var user = await users.FindByEmailAsync(input.Email.Trim());
        if (user is null || !user.Active) return null;
        if (!(await signIn.CheckPasswordSignInAsync(user, input.Password, lockoutOnFailure: true)).Succeeded) return null;
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(Math.Clamp(config.GetValue("Jwt:Minutes", 30), 5, 120));
        var session = new LoginSession { UserId = user.Id, ExpiresAt = expires, SecurityStamp = user.SecurityStamp! };
        db.Sessions.Add(session);
        await db.Save();
        var person = await Profile(user);
        var claims = new List<Claim> { new("sub", user.Id), new("sid", session.Id.ToString()) };
        claims.AddRange(person.Roles.Select(r => new Claim("role", r)));
        var token = new JwtSecurityToken(Issuer, Audience, claims, now.UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(token), expires, person);
    }

    public async Task<bool> ValidSession(ClaimsPrincipal principal)
    {
        var id = principal.FindFirstValue("sub");
        if (id is null || !Guid.TryParse(principal.FindFirstValue("sid"), out var sid)) return false;
        var now = clock.GetUtcNow();
        return await (from session in db.Sessions
                      join user in db.Users on session.UserId equals user.Id
                      where session.Id == sid && user.Id == id && session.RevokedAt == null && session.ExpiresAt > now
                          && user.Active && session.SecurityStamp == user.SecurityStamp
                      select session.Id).AnyAsync();
    }

    public async Task Logout(ClaimsPrincipal principal)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sid"), out var sid)) return;
        var id = principal.FindFirstValue("sub");
        var now = clock.GetUtcNow();
        await db.Sessions.Where(s => s.Id == sid && s.UserId == id && s.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now));
    }

    private async Task<Person> Profile(User u) => new(u.Id, u.Email!, u.DisplayName, u.Active, (await users.GetRolesAsync(u)).ToArray());
    public async Task<Person> Profile(string id) => await Profile(await Get(id));
    private async Task<User> Get(string id) => await users.FindByIdAsync(id) ?? throw new MissingResource();
    public Task<Person[]> Directory() => people.Directory();

    public async Task<Person> Register(string? actor, RegisterInput input)
    {
        ValidateRole(input.Role);
        await using var tx = await db.Database.BeginTransactionAsync();
        var user = new User { UserName = input.Email.Trim(), Email = input.Email.Trim(), DisplayName = input.DisplayName.Trim() };
        Check(await users.CreateAsync(user, input.Password));
        Check(await users.AddToRoleAsync(user, input.Role));
        operations.Audit(actor, "UserRegistered", "User", user.Id, null, input.Role, clock.GetUtcNow());
        await db.Save();
        await tx.CommitAsync();
        return await Profile(user);
    }

    public async Task<Person> Update(string actor, string id, UpdateUser input)
    {
        ValidateRole(input.Role);
        if (actor == id) throw new RuleViolation("Ask another administrator to modify your account.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var user = await Get(id);
        var previous = await users.GetRolesAsync(user);
        var previousActive = user.Active;
        var changedRole = previous.Count != 1 || previous[0] != input.Role;
        if (!changedRole && previousActive == input.Active) return await Profile(user);
        if (previous.Contains(Roles.Administrator) && previousActive && (!input.Active || input.Role != Roles.Administrator)
            && (await users.GetUsersInRoleAsync(Roles.Administrator)).Count(u => u.Active) <= 1)
            throw new RuleViolation("At least one active administrator is required.");
        if (changedRole)
        {
            if (previous.Count > 0) Check(await users.RemoveFromRolesAsync(user, previous));
            Check(await users.AddToRoleAsync(user, input.Role));
        }
        user.Active = input.Active;
        Check(await users.UpdateSecurityStampAsync(user));
        operations.Audit(actor, "UserUpdated", "User", id, $"{previousActive}/{string.Join(',', previous)}",
            $"{input.Active}/{input.Role}", clock.GetUtcNow());
        await db.Save();
        await tx.CommitAsync();
        return await Profile(user);
    }

    private static void ValidateRole(string role)
    {
        if (!Roles.All.Contains(role)) throw new RuleViolation("Choose a supported role.");
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded) throw new RuleViolation(string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    public async Task Initialize(bool development)
    {
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role)) Check(await roles.CreateAsync(new IdentityRole(role)));
        var email = config["Bootstrap:Email"];
        var password = config["Bootstrap:Password"];
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password) && await users.FindByEmailAsync(email) is null)
            await Register(null, new(email, "ServiceFlow administrator", password, Roles.Administrator));
        if (development && config.GetValue("Bootstrap:Demo", false))
        {
            var demoPassword = config["Bootstrap:DemoPassword"];
            if (string.IsNullOrWhiteSpace(demoPassword)) throw new InvalidOperationException("Configure Bootstrap__DemoPassword for demo accounts.");
            await SeedDemo(demoPassword);
        }
    }
}
