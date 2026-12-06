using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Cryptography;
using System.Text;

namespace Money.Api.Controllers;

internal sealed class FileDropKeyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        var key = http.RequestServices.GetRequiredService<IConfiguration>()["FileDrop:Key"];

        if (string.IsNullOrWhiteSpace(key) ||
            !http.Request.Headers.TryGetValue("X-Auth-Header", out var supplied) ||
            supplied.Count != 1 ||
            !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(key)),
                SHA256.HashData(Encoding.UTF8.GetBytes(supplied.ToString()))))
        {
            context.Result = new UnauthorizedResult();
        }
    }
}
