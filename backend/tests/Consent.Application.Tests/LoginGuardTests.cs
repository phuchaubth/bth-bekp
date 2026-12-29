using System.Security.Cryptography;
using System.Text;
using Consent.Application.Auth;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Identity;

namespace Consent.Application.Tests;

/// <summary>Quyết định 175: đăng nhập sai nhiều lần thì phải kèm lời giải bài tính của máy chủ.</summary>
public sealed class LoginGuardTests
{
    private const string Password = AppTestContext.DefaultPassword;
    private const string Wrong = "Sai-Mat-Khau-1";

    private readonly AppTestContext _ctx = new();
    private readonly AuthService _service;

    public LoginGuardTests()
    {
        _ctx.Options.ChallengeAfterFailures = 3;
        _ctx.AddUser("bacsi");
        _service = _ctx.CreateAuthService();
    }

    [Theory]
    [InlineData("bacsi")]
    [InlineData("khong-ton-tai")]
    public async Task AfterThreeWrongPasswords_TheNextLoginNeedsAProof_ForRealAndUnknownNamesAlike(string userName)
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal("auth.invalid_credentials", await CodeAsync(userName, Wrong));
        }

        var audits = _ctx.Store.AuditLogs.Count;
        var result = await _service.LoginAsync(new LoginRequest(userName.ToUpperInvariant(), Password), CancellationToken.None);

        Assert.Equal("auth.challenge_required", result.Error!.Code);
        Assert.IsType<LoginChallenge>(result.Error.Metadata!["challenge"]);
        // Mật khẩu không được kiểm tra, không ghi gì vào CSDL.
        Assert.Equal(audits, _ctx.Store.AuditLogs.Count);
        Assert.Equal("auth.invalid_credentials", await CodeAsync("nguoi-khac", Wrong));
    }

    [Fact]
    public async Task ACorrectProof_LetsTheLoginThrough_AndClearsTheCount()
    {
        var challenge = await ChallengeAsync();

        Assert.True((await _service.LoginAsync(new LoginRequest("bacsi", Password, Solve(challenge)), CancellationToken.None)).IsSuccess);
        Assert.Null(await CodeAsync("bacsi", Password));
    }

    [Fact]
    public async Task AProof_WorksOnce_NotAfterItExpires_AndNotWhenAltered()
    {
        var proof = Solve(await ChallengeAsync());

        foreach (var bad in new[]
        {
            proof with { Number = proof.Number == 0 ? 1 : proof.Number - 1 },
            proof with { Number = -1 },
            proof with { Signature = new string('0', 64) },
            proof with { Salt = proof.Salt!.Replace(".", ".9", StringComparison.Ordinal) },
            proof with { Hash = null },
            SelfMade(),
        })
        {
            Assert.Equal("auth.challenge_required", await CodeAsync("bacsi", Password, bad));
        }

        Assert.Equal("auth.invalid_credentials", await CodeAsync("bacsi", Wrong, proof));
        Assert.Equal("auth.challenge_required", await CodeAsync("bacsi", Password, proof));

        var late = Solve(await ChallengeAsync(0));
        _ctx.Clock.Advance(LoginGuard.ChallengeLifetime);
        Assert.Equal("auth.challenge_required", await CodeAsync("bacsi", Password, late));
    }

    [Fact]
    public async Task WithProofs_TheAccountStillLocksAfterFiveWrongPasswords()
    {
        await ChallengeAsync();
        Assert.Equal("auth.invalid_credentials", await CodeAsync("bacsi", Wrong, Solve(await ChallengeAsync(0))));
        Assert.Equal("auth.locked_out", await CodeAsync("bacsi", Wrong, Solve(await ChallengeAsync(0))));
    }

    [Fact]
    public async Task TryingManyNames_FromOneAddress_NeedsAProof_EvenAfterACorrectLogin_ButNotFromAnotherAddress()
    {
        for (var i = 0; i < _ctx.Options.ChallengeAfterFailuresPerAddress; i++)
        {
            Assert.Equal("auth.invalid_credentials", await CodeAsync("ten" + i, Wrong));
        }

        Assert.Equal("auth.challenge_required", await CodeAsync("bacsi", Password));
        Assert.True((await _service.LoginAsync(new LoginRequest("bacsi", Password, Solve(await ChallengeAsync(0))), CancellationToken.None)).IsSuccess);
        Assert.Equal("auth.challenge_required", await CodeAsync("bacsi", Password));

        _ctx.Request.IpAddress = "192.0.2.7";
        Assert.Null(await CodeAsync("bacsi", Password));
    }

    [Fact]
    public async Task TheCount_IsForgottenAfterFifteenMinutes_AndZeroTurnsTheCheckOff()
    {
        await ChallengeAsync();
        _ctx.Clock.Advance(LoginGuard.FailureWindow);
        Assert.Null(await CodeAsync("bacsi", Password));

        await ChallengeAsync();
        _ctx.Options.ChallengeAfterFailures = 0;
        Assert.Null(await CodeAsync("bacsi", Password));
    }

    [Fact]
    public async Task ACorrectPasswordOfAnInactiveAccount_IsNotCounted()
    {
        _ctx.AddUser("nghiviec", active: false);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("auth.inactive", await CodeAsync("nghiviec", Password));
        }
    }

    [Fact]
    public void TheNumberOfRememberedNames_IsBounded_OldestFirst()
    {
        var guard = _ctx.LoginGuard;
        var now = _ctx.Clock.UtcNow;
        for (var i = 0; i < 3; i++)
        {
            guard.Failed("dau", null, now);
            guard.Failed("sau", null, now.AddSeconds(1));
        }

        for (var i = 0; i < LoginGuard.MaxEntries - 1; i++)
        {
            guard.Failed("ten" + i, null, now.AddSeconds(2));
        }

        Assert.False(guard.IsRequired("dau", null, now.AddSeconds(3)));
        Assert.True(guard.IsRequired("sau", null, now.AddSeconds(3)));
    }

    private async Task<string?> CodeAsync(string userName, string password, LoginProof? proof = null) =>
        (await _service.LoginAsync(new LoginRequest(userName, password, proof), CancellationToken.None)).Error?.Code;

    private async Task<LoginChallenge> ChallengeAsync(int wrong = 3)
    {
        for (var i = 0; i < wrong; i++)
        {
            await CodeAsync("bacsi", Wrong);
        }

        var error = (await _service.LoginAsync(new LoginRequest("bacsi", Password), CancellationToken.None)).Error!;
        return (LoginChallenge)error.Metadata!["challenge"]!;
    }

    private static LoginProof Solve(LoginChallenge challenge) => new(
        challenge.Salt, challenge.Hash, challenge.Signature,
        Enumerable.Range(0, challenge.MaxNumber + 1).First(n => Hash(challenge.Salt + n) == challenge.Hash));

    /// <summary>Bài tự soạn, không có chữ ký của máy chủ.</summary>
    private static LoginProof SelfMade() => new("abc.99999999999.", Hash("abc.99999999999.7"), new string('a', 64), 7);

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
