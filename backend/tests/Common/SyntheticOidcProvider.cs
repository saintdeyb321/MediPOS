using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace MediPOS.TestSupport;

internal sealed class SyntheticOidcProvider(string callbackUri) : HttpMessageHandler
{
    internal const string ClientId = "synthetic-client.apps.googleusercontent.com";
    internal const string AccessToken = "synthetic_private_google_access_token";
    internal const string RefreshToken = "synthetic_private_google_refresh_token";
    private readonly RSA _key = RSA.Create(2048);
    internal OpenIdConnectConfiguration Configuration()
    {
        var metadata = new OpenIdConnectConfiguration
        {
            Issuer = "https://accounts.google.com",
            AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth",
            TokenEndpoint = "https://oauth2.googleapis.com/token",
        };
        metadata.SigningKeys.Add(SigningKey);
        return metadata;
    }

    private RsaSecurityKey SigningKey => new(_key) { KeyId = "synthetic-key" };
    internal string Nonce = "";
    internal string Challenge = "";
    internal string Subject = "subject-one";
    internal string Email = "same@example.test";
    internal bool? EmailVerified;
    internal string? Defect { get; set; }
    internal bool PkceVerified;
    internal TaskCompletionSource? ExchangeEntered { get; set; }
    internal TaskCompletionSource? ReleaseExchange { get; set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ExchangeEntered?.TrySetResult();
        if (ReleaseExchange is not null) await ReleaseExchange.Task.WaitAsync(cancellationToken);
        Assert.Equal("https://oauth2.googleapis.com/token", request.RequestUri!.AbsoluteUri);
        var fields = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
        Assert.Equal(callbackUri, fields["redirect_uri"].ToString());
        Assert.Equal(ClientId, fields["client_id"].ToString());
        var verifier = fields["code_verifier"].ToString();
        PkceVerified = Base64UrlEncoder.Encode(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier))) == Challenge;
        Assert.True(PkceVerified);
        var claims = new Dictionary<string, object> { ["sub"] = Subject, ["email"] = Email, ["name"] = "Usuario sintético", ["nonce"] = Defect == "nonce" ? "synthetic_private_wrong_nonce" : Nonce };
        if (EmailVerified is { } verified) claims.Add("email_verified", verified);
        if (Defect == "missing_nonce") claims.Remove("nonce");
        if (Defect == "missing_sub") claims.Remove("sub");
        using var wrongKey = RSA.Create(2048);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Defect == "issuer" ? "https://synthetic_private_invalid_issuer" : "https://accounts.google.com",
            Audience = Defect == "audience" ? "synthetic_private_wrong_client" : ClientId,
            IssuedAt = DateTime.UtcNow.AddHours(-3),
            NotBefore = Defect == "future" ? DateTime.UtcNow.AddHours(2) : DateTime.UtcNow.AddHours(-3),
            Expires = Defect == "expired" ? DateTime.UtcNow.AddHours(-2) : DateTime.UtcNow.AddHours(3),
            Claims = claims,
            SigningCredentials = new SigningCredentials(Defect == "signature" ? new RsaSecurityKey(wrongKey) { KeyId = "synthetic-key" } : SigningKey, SecurityAlgorithms.RsaSha256),
        });
        return new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                id_token = token,
                access_token = AccessToken,
                refresh_token = RefreshToken,
                token_type = "Bearer",
                expires_in = 3600
            }), System.Text.Encoding.UTF8, "application/json")
        };
    }
    protected override void Dispose(bool disposing) { if (disposing) _key.Dispose(); base.Dispose(disposing); }
}
