using DressTrack.Api.Auth;
using DressTrack.Api.Data;
using DressTrack.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Endpoints;

public record LoginRequest(string Login, string Password);

public record LoginResponse(string Token);

public static class AuthEndpoints
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private const string InvalidCredentialsMessage = "Неверный логин или пароль";
    private static readonly PasswordHasher<User> Hasher = new();
    private static readonly User TimingDummyUser = new() { Login = "-", DisplayName = "-" };
    private static readonly string TimingDummyHash = Hasher.HashPassword(TimingDummyUser, "-");

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/login", LoginAsync).AllowAnonymous();
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, AppDbContext db,
        TokenIssuer tokens, TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Login == request.Login);
        if (user is null || user.LockoutEnd > now)
        {
            Hasher.VerifyHashedPassword(TimingDummyUser, TimingDummyHash, request.Password ?? "");
            return InvalidCredentials();
        }

        var verification = Hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password ?? "");
        if (verification == PasswordVerificationResult.Failed)
        {
            await RegisterFailedLoginAsync(db, user.Id, now);
            return InvalidCredentials();
        }

        await db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.FailedLoginCount, 0)
                .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null));
        return Results.Ok(new LoginResponse(tokens.Issue(user)));
    }

    private static async Task RegisterFailedLoginAsync(AppDbContext db, Guid userId,
        DateTimeOffset now)
    {
        await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.FailedLoginCount, u => u.FailedLoginCount + 1));
        await db.Users.Where(u => u.Id == userId && u.FailedLoginCount >= MaxFailedLogins)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.FailedLoginCount, 0)
                .SetProperty(u => u.LockoutEnd, now + LockoutDuration));
    }

    private static IResult InvalidCredentials() =>
        Results.Problem(InvalidCredentialsMessage, statusCode: StatusCodes.Status401Unauthorized);
}
