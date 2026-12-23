using Microsoft.IdentityModel.Tokens;
using System;

namespace HetsApi.Observability
{
    public static class SignInFailureReasons
    {
        /// <summary>Normal in small numbers, for example when a laptop wakes up with an old session.</summary>
        public const string ExpiredToken = "expired_token";
        public const string InvalidToken = "invalid_token";

        /// <summary>The user has no HETS account or permission to sign in, or the account is inactive.</summary>
        public const string UnknownUser = "unknown_user";

        /// <summary>The API failed while checking the token, for example because SSO or the database was unavailable.</summary>
        public const string Error = "error";

        public static string FromException(Exception exception) => exception switch
        {
            SecurityTokenExpiredException => ExpiredToken,
            // a malformed token throws the second one, which isn't a SecurityTokenException
            SecurityTokenException or SecurityTokenArgumentException => InvalidToken,
            _ => Error
        };
    }
}
