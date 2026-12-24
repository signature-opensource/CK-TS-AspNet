using CK.AppIdentity;
using CK.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace CK.TypeScript;

/// <summary>
/// How the built files ("dist") of a client application are served: the caching, the security headers and the
/// <see cref="StaticFileOptions"/> that make sense in configuration. Enabled by default: a client application is always
/// served with the defaults below, its "Local:PartyClient:{Name}:Hosting:StaticFiles" section only changes them, and
/// <c>"StaticFiles": false</c> serves the files without these headers (when a proxy or a CDN in front sets them).
/// <para>
/// The caching, by kind of file:
/// <list type="bullet">
///   <item>the HTML files ("index.html", also served for the client routes): <c>Cache-Control: no-cache</c> (always
///   revalidated, the ETag makes it cheap);</item>
///   <item>the hashed files (the name matches <c>HashedFilePattern</c>, by default a '-' and 8 base32 characters before
///   the extension: the esbuild names of the Angular builder, "main-VMMCN5NP.js"): <c>public, max-age=31536000, immutable</c>;</item>
///   <item>the other files (the copied assets, that can change without changing name): <c>no-cache</c>, or
///   <c>public, max-age=...</c> with <c>AssetsMaxAge</c>.</item>
/// </list>
/// </para>
/// <para>
/// The security headers: <c>X-Content-Type-Options: nosniff</c> and <c>Referrer-Policy: strict-origin-when-cross-origin</c>
/// on every file, <c>Content-Security-Policy: frame-ancestors 'none'</c> on the HTML files (only that directive: a full policy
/// is the application's to write, with <c>ContentSecurityPolicy</c>).
/// </para>
/// Its model is <see cref="StaticFilesConfiguration"/>:
/// <code>
/// "StaticFiles": {
///   "HashedFilePattern": "-[A-Z2-7]{8}\\.[A-Za-z0-9.]+$", // The default: a regular expression on the file name.
///   "AssetsMaxAge": "01:00:00",                           // A TimeSpan. Default: 0 (no-cache).
///   "ContentSecurityPolicy": "frame-ancestors 'none'",    // The default, on the HTML files. Empty: none.
///   "Headers": { "Permissions-Policy": "camera=()",       // Added to every file...
///                "Referrer-Policy": "" },                 // ...or removed with an empty value.
///   "ContentTypes": { ".custom": "application/x-custom",  // Added...
///                     ".exe": "" },                       // ...or removed with an empty value.
///   "ServeUnknownFileTypes": false,                       // The default.
///   "DefaultContentType": "application/octet-stream",     // The default (with ServeUnknownFileTypes).
///   "RedirectToAppendTrailingSlash": true                 // The default.
/// }
/// </code>
/// </summary>
[PartyClientFeatureOption( "StaticFiles", OptOut = true )]
public sealed partial class StaticFilesOption : HostingClientOption
{
    const string _noCache = "no-cache";
    const string _immutable = "public, max-age=31536000, immutable";
    const string _defaultContentSecurityPolicy = "frame-ancestors 'none'";

    [GeneratedRegex( @"-[A-Z2-7]{8}\.[A-Za-z0-9.]+$", RegexOptions.CultureInvariant )]
    private static partial Regex DefaultHashedFilePattern();

    readonly Regex _hashedFilePattern = DefaultHashedFilePattern();
    readonly string _assetsCacheControl = _noCache;
    readonly string? _contentSecurityPolicy = _defaultContentSecurityPolicy;
    readonly KeyValuePair<string, string>[] _headers;
    readonly FileExtensionContentTypeProvider _contentTypes = new();
    readonly bool _serveUnknownFileTypes;
    readonly string? _defaultContentType;
    readonly bool _redirectToAppendTrailingSlash = true;

    /// <summary>
    /// Initializes a new <see cref="StaticFilesOption"/> from its (checked) model.
    /// </summary>
    /// <param name="configuration">The model of the "StaticFiles" section of the hosting (its defaults when the section is absent or <c>true</c>).</param>
    public StaticFilesOption( StaticFilesConfiguration configuration )
    {
        var headers = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase )
        {
            { "X-Content-Type-Options", "nosniff" },
            { "Referrer-Policy", "strict-origin-when-cross-origin" }
        };
        if( configuration.HashedFilePattern != null )
        {
            _hashedFilePattern = new Regex( configuration.HashedFilePattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds( 100 ) );
        }
        if( configuration.AssetsMaxAge is TimeSpan m )
        {
            var seconds = (long)m.TotalSeconds;
            _assetsCacheControl = seconds == 0 ? _noCache : $"public, max-age={seconds}";
        }
        if( configuration.ContentSecurityPolicy != null )
        {
            _contentSecurityPolicy = configuration.ContentSecurityPolicy.Length == 0 ? null : configuration.ContentSecurityPolicy;
        }
        if( configuration.Headers != null )
        {
            foreach( var (name, value) in configuration.Headers )
            {
                if( value.Length == 0 ) headers.Remove( name );
                else headers[name] = value;
            }
        }
        if( configuration.ContentTypes != null )
        {
            foreach( var (extension, contentType) in configuration.ContentTypes )
            {
                if( contentType.Length == 0 ) _contentTypes.Mappings.Remove( extension );
                else _contentTypes.Mappings[extension] = contentType;
            }
        }
        _serveUnknownFileTypes = configuration.ServeUnknownFileTypes;
        _redirectToAppendTrailingSlash = configuration.RedirectToAppendTrailingSlash;
        _defaultContentType = configuration.DefaultContentType;
        _headers = headers.ToArray();
    }

    /// <summary>
    /// Creates the options of the static file middleware (and of the fallback to "index.html") of a client application.
    /// </summary>
    /// <param name="fileProvider">The built files of the client application.</param>
    /// <param name="requestPath">The request path of the client application.</param>
    /// <returns>The options.</returns>
    public StaticFileOptions CreateStaticFileOptions( IFileProvider fileProvider, PathString requestPath )
    {
        var options = new StaticFileOptions
        {
            FileProvider = fileProvider,
            RequestPath = requestPath,
            ContentTypeProvider = _contentTypes,
            ServeUnknownFileTypes = _serveUnknownFileTypes,
            RedirectToAppendTrailingSlash = _redirectToAppendTrailingSlash,
            OnPrepareResponse = OnPrepareResponse
        };
        if( _defaultContentType != null ) options.DefaultContentType = _defaultContentType;
        return options;
    }

    /// <summary>
    /// Creates the options of the default files middleware (that serves "index.html" for a folder) of a client application.
    /// </summary>
    /// <param name="fileProvider">The built files of the client application.</param>
    /// <param name="requestPath">The request path of the client application.</param>
    /// <returns>The options.</returns>
    public DefaultFilesOptions CreateDefaultFilesOptions( IFileProvider fileProvider, PathString requestPath )
    {
        return new DefaultFilesOptions
        {
            FileProvider = fileProvider,
            RequestPath = requestPath,
            RedirectToAppendTrailingSlash = _redirectToAppendTrailingSlash
        };
    }

    // Called for every response of a file (200, 304, 206...): the content type is set.
    void OnPrepareResponse( StaticFileResponseContext ctx )
    {
        var headers = ctx.Context.Response.Headers;
        var isHtml = ctx.Context.Response.ContentType?.StartsWith( "text/html", StringComparison.OrdinalIgnoreCase ) is true;
        headers.CacheControl = isHtml
                                ? _noCache
                                : _hashedFilePattern.IsMatch( ctx.File.Name ) ? _immutable : _assetsCacheControl;
        foreach( var (name, value) in _headers )
        {
            headers[name] = value;
        }
        if( isHtml && _contentSecurityPolicy != null ) headers.ContentSecurityPolicy = _contentSecurityPolicy;
    }
}

/// <summary>
/// The configuration model of the <see cref="StaticFilesOption"/>: every key is optional (the defaults of the option).
/// </summary>
[ConfigurationModel]
public sealed class StaticFilesConfiguration : IConfigurationModel
{
    /// <summary>
    /// Gets the regular expression on the file name of the hashed files (served as immutable). Default: a '-' and 8 base32
    /// characters before the extension (the esbuild names of the Angular builder).
    /// </summary>
    public string? HashedFilePattern { get; init; }

    /// <summary>
    /// Gets the max-age of the other files (the copied assets). Default: none ("no-cache").
    /// </summary>
    public TimeSpan? AssetsMaxAge { get; init; }

    /// <summary>
    /// Gets the Content-Security-Policy of the HTML files. Default: "frame-ancestors 'none'". Empty: none.
    /// </summary>
    public string? ContentSecurityPolicy { get; init; }

    /// <summary>
    /// Gets the headers added to every file, or removed with an empty value. Cache-Control and Content-Security-Policy
    /// are set by the option (<see cref="AssetsMaxAge"/>, <see cref="ContentSecurityPolicy"/>).
    /// </summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>
    /// Gets the content types by extension (that starts with a dot), added or removed with an empty value.
    /// </summary>
    public IReadOnlyDictionary<string, string>? ContentTypes { get; init; }

    /// <summary>
    /// Gets whether the files of an unknown type are served (with the <see cref="DefaultContentType"/>). Default: false.
    /// </summary>
    public bool ServeUnknownFileTypes { get; init; }

    /// <summary>
    /// Gets the content type of the files of an unknown type. Default: "application/octet-stream".
    /// </summary>
    public string? DefaultContentType { get; init; }

    /// <summary>
    /// Gets whether a request of a folder without its trailing slash is redirected. Default: true.
    /// </summary>
    public bool RedirectToAppendTrailingSlash { get; init; } = true;

    /// <summary>
    /// Checks the regular expression, the max-age, the headers, the extensions and the default content type.
    /// </summary>
    /// <param name="context">The validation context.</param>
    public void Validate( IConfigurationValidationContext context )
    {
        if( HashedFilePattern != null )
        {
            try
            {
                _ = new Regex( HashedFilePattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds( 100 ) );
            }
            catch( ArgumentException )
            {
                context.Error( $"'{context.Path}:HashedFilePattern' is '{HashedFilePattern}': a regular expression is expected." );
            }
        }
        if( AssetsMaxAge < TimeSpan.Zero ) context.Error( $"'{context.Path}:AssetsMaxAge' is '{AssetsMaxAge}': a positive TimeSpan is expected (like \"01:00:00\")." );
        if( Headers != null )
        {
            foreach( var h in Headers.Keys )
            {
                if( h.Equals( "Cache-Control", StringComparison.OrdinalIgnoreCase )
                    || h.Equals( "Content-Security-Policy", StringComparison.OrdinalIgnoreCase ) )
                {
                    context.Error( $"'{context.Path}:Headers:{h}': the {h} header is set by the option (use \"AssetsMaxAge\" or \"ContentSecurityPolicy\")." );
                }
            }
        }
        if( ContentTypes != null )
        {
            foreach( var e in ContentTypes.Keys )
            {
                if( !e.StartsWith( '.' ) ) context.Error( $"'{context.Path}:ContentTypes:{e}': an extension (that starts with a dot) is expected." );
            }
        }
        if( DefaultContentType?.Length == 0 ) context.Error( $"'{context.Path}:DefaultContentType' is empty: a content type is expected." );
    }
}
