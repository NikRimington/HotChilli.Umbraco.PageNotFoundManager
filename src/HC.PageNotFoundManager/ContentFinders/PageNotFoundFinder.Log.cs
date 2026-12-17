using System;
using Microsoft.Extensions.Logging;

namespace HC.PageNotFoundManager.ContentFinders;

// Everything logged per request is Debug: unmatched URLs are routine (bots, scanners, old links)
// and logging them at Information or above floods the log on public sites.
public partial class PageNotFoundFinder
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "PageNotFoundManager: Ignored {Count} empty value(s) in ExcludePaths; an empty value would exclude every path")]
    private partial void LogEmptyExcludePathsIgnored(int count);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: Processing request for {Uri} (culture: {Culture})")]
    private partial void LogRequestReceived(string uri, string? culture);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: Path {Uri} excluded by rule \"{MatchedPath}\" (configured paths: [{ExcludePaths}])")]
    private partial void LogExcludedPath(string uri, string matchedPath, string excludePaths);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: No domain on request, resolved start node ID: {StartNodeId}")]
    private partial void LogDomainResolved(int? startNodeId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: Domain from request: {DomainName}, content ID: {ContentId}")]
    private partial void LogDomainFromRequest(string domainName, int? contentId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: Domain matched: {DomainName} (root content ID: {RootContentId})")]
    private partial void LogDomainMatched(string domainName, int? rootContentId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: No domain matched from {DomainCount} configured domain(s)")]
    private partial void LogNoDomainMatched(int domainCount);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: No domains configured in Umbraco")]
    private partial void LogNoDomainsConfigured();

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: Route resolution for \"{OriginalUri}\": closest route \"{MatchedRoute}\" → {DocumentKey}")]
    private partial void LogRouteResolution(string originalUri, string matchedRoute, Guid? documentKey);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: No content node found for any parent route of \"{Uri}\". Check that content is published and routes are up to date.")]
    private partial void LogNoContentNodeFound(string uri);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: 404 page {NotFoundPageKey} configured on {NodeKey}")]
    private partial void LogNotFoundConfig(Guid nodeKey, Guid notFoundPageKey);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: 404 page {NotFoundPageKey} configured on {NodeKey} is not published, checking further up")]
    private partial void LogNotFoundPageUnavailable(Guid notFoundPageKey, Guid nodeKey);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: No 404 page configured for any ancestor of \"{Uri}\"")]
    private partial void LogNo404PageConfigured(string uri);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PageNotFoundManager: Serving 404 page \"{Name}\" ({Key}) for \"{Uri}\"")]
    private partial void LogServing404Page(string name, Guid key, string uri);

    [LoggerMessage(Level = LogLevel.Error, Message = "PageNotFoundManager: Error finding content for {RequestUri}")]
    private partial void LogError(Exception ex, Uri requestUri);
}
