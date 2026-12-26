using Combince.Modules.Posts.Core.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Combince.Modules.Posts.Infrastructure.Media;

public class MediaUrlBuilder : IMediaUrlBuilder
{
    private readonly MediaOptions _options;
    private readonly IHttpContextAccessor _http;

    public MediaUrlBuilder(IOptions<MediaOptions> options, IHttpContextAccessor http)
    {
        _options = options.Value;
        _http = http;
    }

    public string? ToPublicUrl(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;

        // Eski kayıtlar: tam URL saklanmış (ör: http://localhost:5041/uploads/posts/x.jpg) -> isteğin adresiyle yeniden yaz
        if (Uri.TryCreate(key, UriKind.Absolute, out var absolute) &&
            (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            var currentBase = BaseUrl();
            return currentBase == null ? key : currentBase + absolute.PathAndQuery;
        }

        var baseUrl = BaseUrl() ?? string.Empty;
        return $"{baseUrl}{_options.RequestPath.TrimEnd('/')}/{key.TrimStart('/')}";
    }

    private string? BaseUrl()
    {
        if (!string.IsNullOrWhiteSpace(_options.PublicBaseUrl))
            return _options.PublicBaseUrl!.TrimEnd('/');

        var req = _http.HttpContext?.Request;
        return req == null ? null : $"{req.Scheme}://{req.Host}{req.PathBase}";
    }
}
