using System;
using System.Linq;
using System.Threading.Tasks;
using HC.PageNotFoundManager.Config;
using HC.PageNotFoundManager.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;

namespace HC.PageNotFoundManager.ContentFinders;

public partial class PageNotFoundFinder : IContentLastChanceFinder
{
    private readonly IPageNotFoundService config;
    private readonly string[] excludePaths;

    private readonly ILogger<PageNotFoundFinder> logger;

    private readonly IDomainService domainService;

    private readonly IUmbracoContextFactory umbracoContextFactory;
    private readonly IDocumentUrlService documentUrlService;
    private readonly IDocumentNavigationQueryService documentNavigationQueryService;

    public PageNotFoundFinder(
        IDomainService domainService,
        IUmbracoContextFactory umbracoContextFactory,
        IDocumentUrlService documentUrlService,
        IDocumentNavigationQueryService documentNavigationQueryService,
        IPageNotFoundService config,
        IOptions<PageNotFoundManagerSettings> pageNotFoundManagerSettings,
        ILogger<PageNotFoundFinder> logger)
    {
        this.domainService = domainService ?? throw new ArgumentNullException(nameof(domainService));
        this.umbracoContextFactory =
            umbracoContextFactory ?? throw new ArgumentNullException(nameof(umbracoContextFactory));
        this.documentUrlService = documentUrlService;
        this.documentNavigationQueryService = documentNavigationQueryService;
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.logger = logger;

        var settings = pageNotFoundManagerSettings.Value ?? throw new ArgumentNullException(nameof(pageNotFoundManagerSettings));

        // ExcludePaths builds a new array on every read, so resolve it once. An empty entry would
        // match every path and silently turn the finder off, so drop those and say so.
        var configuredExcludePaths = settings.ExcludePaths;
        excludePaths = configuredExcludePaths.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        if (excludePaths.Length != configuredExcludePaths.Length)
        {
            LogEmptyExcludePathsIgnored(configuredExcludePaths.Length - excludePaths.Length);
        }
    }

    public async Task<bool> TryFindContent(IPublishedRequestBuilder request)
    {
        try
        {
            string uri = request.AbsolutePathDecoded;

            LogRequestReceived(uri, request.Culture);

            var matchedExcludePath = excludePaths.FirstOrDefault(p => uri.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            if (matchedExcludePath != null)
            {
                if (logger.IsEnabled(LogLevel.Debug))
                {
                    LogExcludedPath(uri, matchedExcludePath, string.Join(", ", excludePaths.Select(p => $"\"{p}\"")));
                }

                return false;
            }

            int? documentStartNodeId;
            if (request.Domain is null)
            {
                documentStartNodeId = await GetDomain(request);
                LogDomainResolved(documentStartNodeId);
            }
            else
            {
                documentStartNodeId = request.Domain.ContentId;
                LogDomainFromRequest(request.Domain.Name, documentStartNodeId);
            }

            var documentKey = FindClosestDocumentKey(uri, request.Culture, documentStartNodeId, out var matchedRoute);

            LogRouteResolution(uri, matchedRoute, documentKey);

            if (documentKey == null)
            {
                LogNoContentNodeFound(uri);
                return false;
            }

            using var umbracoContext = umbracoContextFactory.EnsureUmbracoContext();

            var content = FindNotFoundPage(documentKey.Value, umbracoContext.UmbracoContext.Content);
            if (content == null)
            {
                LogNo404PageConfigured(uri);
                return false;
            }

            LogServing404Page(content.Name, content.Key, uri);
            request.SetResponseStatus(404);
            request.SetPublishedContent(content);
            return true;
        }
        catch (Exception ex)
        {
            LogError(ex, request.Uri);
            return false;
        }
    }

    /// <summary>
    /// Finds the closest routable document by removing one path segment at a time,
    /// e.g. /a/b/c → /a/b → /a → /.
    /// </summary>
    private Guid? FindClosestDocumentKey(string path, string? culture, int? documentStartNodeId, out string matchedRoute)
    {
        var route = path;
        while (true)
        {
            var documentKey = documentUrlService.GetDocumentKeyByRoute(route, culture, documentStartNodeId, false);
            if (documentKey != null || route.Length <= 1)
            {
                matchedRoute = route;
                return documentKey;
            }

            var trimmed = route.TrimEnd('/');
            if (trimmed.Length != route.Length)
            {
                // Try "/a/b" after "/a/b/" before dropping the segment.
                route = trimmed.Length == 0 ? "/" : trimmed;
                continue;
            }

            var lastSlash = trimmed.LastIndexOf('/');
            route = lastSlash <= 0 ? "/" : trimmed[..lastSlash];
        }
    }

    /// <summary>
    /// Returns the 404 page that applies to the given document: its own, or the nearest ancestor's.
    /// If a configured 404 page is not published, carries on from above the node it was set on.
    /// </summary>
    private IPublishedContent? FindNotFoundPage(Guid documentKey, IPublishedContentCache? contentCache)
    {
        if (contentCache == null)
        {
            return null;
        }

        Guid? nodeKey = documentKey;
        while (nodeKey != null)
        {
            var nfp = config.GetNotFoundPage(nodeKey.Value);
            if (nfp == null)
            {
                // The node is not in the published cache.
                return null;
            }

            // GetNotFoundPage has already walked the ancestors, so if neither the node nor an
            // ancestor has a 404 page configured there is nothing to look up.
            var owner = nfp.Explicit404 != null ? nfp : nfp.Inherited404;
            if (owner?.Explicit404 is not Guid notFoundPageKey || notFoundPageKey == Guid.Empty)
            {
                return null;
            }

            LogNotFoundConfig(owner.PageId, notFoundPageKey);

            var content = contentCache.GetById(notFoundPageKey);
            if (content != null)
            {
                return content;
            }

            LogNotFoundPageUnavailable(notFoundPageKey, owner.PageId);

            nodeKey = documentNavigationQueryService.TryGetParentKey(owner.PageId, out var parentKey)
                ? parentKey
                : null;
        }

        return null;
    }

    private static bool CurrentRequestStartsWithDomainAndDomainDoesntStartWithHttp(
        IPublishedRequestBuilder request,
        IDomain currentDomain)
    {
        return (request.Uri.Authority.ToLower() + request.Uri.AbsolutePath.ToLower()).StartsWith(
            currentDomain.DomainName.ToLower(), StringComparison.InvariantCultureIgnoreCase);
    }

    private static bool IsCurrentDomainIsAbsoluteAndCurrentRequestStartsWithDomain(
        IPublishedRequestBuilder request,
        IDomain currentDomain)
    {
        return currentDomain.DomainName.StartsWith("http", StringComparison.InvariantCultureIgnoreCase)
               && request.Uri.AbsoluteUri.StartsWith(currentDomain.DomainName.ToLower(), StringComparison.InvariantCultureIgnoreCase);
    }

    //Does not handle relative Domains.
    private async Task<int?> GetDomain(IPublishedRequestBuilder request)
    {
        var domains = (await domainService.GetAllAsync(true)).ToList();

        if (domains.Count != 0)
        {
            //A domain can be defined with or without http(s) so we neet to check for both cases.
            IDomain? domain = null;
            foreach (var currentDomain in domains)
            {
                if (IsCurrentDomainIsAbsoluteAndCurrentRequestStartsWithDomain(request, currentDomain)
                    || CurrentRequestStartsWithDomainAndDomainDoesntStartWithHttp(request, currentDomain))
                {
                    domain = currentDomain;
                    break;
                }
            }

            if (domain != null)
            {
                LogDomainMatched(domain.DomainName, domain.RootContentId);
                return domain.RootContentId;
            }

            LogNoDomainMatched(domains.Count);
        }
        else
        {
            LogNoDomainsConfigured();
        }

        return null;
    }
}
