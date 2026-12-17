using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Identity.API.Models;
using Identity.API.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace EVCharging.Tests;

/// <summary>
/// Bộ kiểm thử đơn vị cho Identity.API: Xác thực PBKDF2 PasswordHasher, Domain Model User và chữ ký JWT Token.
/// </summary>
public class IdentityDomainAndJwtTests
{
    private const string TestSecretKey = "VinFast_EV_Charging_Test_Secret_Key_Must_Be_At_Least_32_Bytes!";
    private const string TestIssuer = "https://identity.evcharging.test";
    private const string TestAudience = "https://api.evcharging.test";

    [Fact]
    public void PasswordHasher_ShouldUseUniqueSaltAndVerifyCorrectly()
    {
        var hash1 = PasswordHasher.Hash("MatKhau@123");
        var hash2 = PasswordHasher.Hash("MatKhau@123");

        // Cùng 1 mật khẩu nhưng phải sinh ra 2 chuỗi băm khác nhau do Salt ngẫu nhiên
        Assert.StartsWith("pbkdf2-sha256$", hash1);
        Assert.NotEqual(hash1, hash2);
        Assert.True(PasswordHasher.Verify("MatKhau@123", hash1));
        Assert.True(PasswordHasher.Verify("MatKhau@123", hash2));
        Assert.False(PasswordHasher.Verify("SaiMatKhau", hash1));
    }

    [Fact]
    public void PasswordHasher_ShouldRemainBackwardCompatibleWithLegacySha256()
    {
        var legacyHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("OldPass@2026")));

        Assert.True(PasswordHasher.Verify("OldPass@2026", legacyHash));
        Assert.False(PasswordHasher.Verify("WrongPass", legacyHash));
    }

    [Fact]
    public void JwtTokenService_ShouldGenerateValidSignedTokenWithExpectedClaims()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = TestSecretKey,
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience,
                ["Jwt:ExpireMinutes"] = "60"
            })
            .Build();

        var service = new JwtTokenService(config);
        var user = new User("taixe_vf8", "vf8@vinfast.vn", PasswordHasher.Hash("Secret@123"), "Driver");

        var token = service.GenerateToken(user);
        Assert.False(string.IsNullOrWhiteSpace(token));

        // Xác thực chữ ký bằng đúng bộ tham số mà ApiGateway sử dụng
        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSecretKey)),
            ValidateIssuer = true,
            ValidIssuer = TestIssuer,
            ValidateAudience = true,
            ValidAudience = TestAudience,
            ValidateLifetime = true
        }, out _);

        Assert.Equal(user.Id.ToString(), principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub));
        Assert.Equal("taixe_vf8", principal.FindFirstValue(JwtRegisteredClaimNames.Name));
        Assert.Equal("Driver", principal.FindFirstValue(ClaimTypes.Role));
    }

    [Fact]
    public void JwtTokenService_TamperedOrWrongKey_ShouldFailValidation()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = TestSecretKey,
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience
            })
            .Build();

        var service = new JwtTokenService(config);
        var user = new User("admin_01", "admin@vinfast.vn", "hash", "Admin");
        var token = service.GenerateToken(user);

        var handler = new JwtSecurityTokenHandler();
        Assert.ThrowsAny<SecurityTokenException>(() =>
            handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("Wrong_Key_That_Must_Not_Validate_Signature_123456!")),
                ValidateIssuer = false,
                ValidateAudience = false
            }, out _));
    }
}
