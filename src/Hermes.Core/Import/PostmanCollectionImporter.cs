using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using static Hermes.Core.Import.PostmanFormat;

namespace Hermes.Core.Import;

/// <summary>Reads Postman Collection Format v2.0 / v2.1.</summary>
public static partial class PostmanCollectionImporter
{
    public static bool LooksLikeCollection(JsonNode? root) =>
        root is JsonObject o && o["info"] is JsonObject info && o["item"] is JsonArray &&
        (Str(info["schema"])?.Contains("collection", StringComparison.OrdinalIgnoreCase) ?? true);

    public static CollectionModel Import(string json) =>
        Import(JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })
               ?? throw new FormatException("Empty document."));

    /// <summary>
    /// True when the file is meant to be a collection even if it is malformed (it has <c>item</c>, or a collection
    /// schema in <c>info</c>), so <see cref="Import(JsonNode, ICollection{ImportException}?)"/> can say what is wrong
    /// instead of the file being called an unknown format.
    /// </summary>
    public static bool IsMeantAsCollection(JsonNode? root) =>
        root is JsonObject o &&
        (o["item"] is not null ||
         (o["info"] is JsonObject info && (Str(info["schema"])?.Contains("collection", StringComparison.OrdinalIgnoreCase) ?? false)));

    /// <summary>
    /// Imports a collection. A problem with the whole file throws <see cref="ImportException"/>; a problem with one
    /// item skips just that item, which is added to <paramref name="skipped"/> (dropped silently when that is null).
    /// A request that has no URL is still imported, as a blank request, and noted in <paramref name="warnings"/>.
    /// </summary>
    public static CollectionModel Import(JsonNode root, ICollection<ImportException>? skipped = null,
        ICollection<string>? warnings = null)
    {
        if (root is not JsonObject document)
        {
            throw new ImportException("A Postman collection must be a JSON object");
        }

        if (document["info"] is not JsonObject info)
        {
            throw new ImportException(document["info"] is null ? "The collection has no `info` section" : "`info` must be an object");
        }

        if (document["item"] is null)
        {
            throw new ImportException("The collection has no `item` list");
        }

        if (document["item"] is not JsonArray items)
        {
            throw new ImportException("`item` must be a list");
        }

        if (UnsupportedSchemaVersion(Str(info["schema"])) is { } version)
        {
            throw new ImportException($"Unsupported Postman schema version {version}; Hermes reads v2.0 and v2.1");
        }

        var collection = new CollectionModel
        {
            Name = Str(info["name"]) ?? "Imported collection",
            Description = Description(info["description"]),
            PostmanId = Str(info["_postman_id"]),
            Auth = ReadAuth(document["auth"]) ?? AuthConfig.NoAuth(),
            Variables = ReadVariables(document["variable"]),
            EventsJson = document["event"]?.ToJsonString(),
        };
        if (collection.Auth.Type == AuthType.Inherit)
        {
            collection.Auth = AuthConfig.NoAuth();
        }

        collection.Items.AddRange(ReadItems(items, "item", skipped, warnings));
        return collection;
    }

    /// <summary>The version of a collection schema URL such as <c>.../collection/v1.0.0/...</c> when it isn't 2.0 or 2.1.</summary>
    private static string? UnsupportedSchemaVersion(string? schema)
    {
        var match = schema is null ? null : SchemaVersion().Match(schema);
        if (match is not { Success: true })
        {
            return null;
        }

        var version = match.Groups["version"].Value;
        return version.StartsWith("2.0") || version.StartsWith("2.1") ? null : version;
    }

    [GeneratedRegex(@"/collection/v(?<version>\d+(\.\d+)*)", RegexOptions.IgnoreCase)]
    private static partial Regex SchemaVersion();

    private static List<CollectionNode> ReadItems(JsonArray items, string path, ICollection<ImportException>? skipped,
        ICollection<string>? warnings)
    {
        var nodes = new List<CollectionNode>();
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index] is null)
            {
                continue;
            }

            try
            {
                nodes.Add(ReadItem(items[index]!, $"{path}[{index}]", skipped, warnings));
            }
            catch (ImportException problem)
            {
                skipped?.Add(problem);
            }
        }
        return nodes;
    }

    private static CollectionNode ReadItem(JsonNode node, string path, ICollection<ImportException>? skipped,
        ICollection<string>? warnings)
    {
        if (node is not JsonObject item)
        {
            throw new ImportException("An item must be an object, not a list or a single value", path);
        }

        var label = Str(item["name"]) is { Length: > 0 } name ? $"\"{name}\"" : "without a name";
        if (item["item"] is null)
        {
            return ReadRequest(item, label, path, warnings);
        }

        if (item["item"] is not JsonArray children)
        {
            throw new ImportException($"The folder {label} has an `item` that isn't a list", $"{path}.item");
        }

        var folder = new FolderModel
        {
            Name = Str(item["name"]) ?? "Folder",
            Description = Description(item["description"]),
            Auth = ReadAuth(item["auth"]) ?? AuthConfig.Inherit(),
            EventsJson = item["event"]?.ToJsonString(),
        };
        folder.Items.AddRange(ReadItems(children, $"{path}.item", skipped, warnings));
        return folder;
    }

    private static HttpRequestModel ReadRequest(JsonObject item, string label, string path, ICollection<string>? warnings)
    {
        var model = new HttpRequestModel
        {
            Name = Str(item["name"]) ?? "Request",
            EventsJson = item["event"]?.ToJsonString(),
        };

        var request = item["request"];
        switch (request)
        {
            case null:
                warnings?.Add(new ImportException($"The item {label} is neither a folder nor a request: it has no `request`", path).Message
                    + "; it was imported as a blank request");
                return model;
            case JsonValue:
                // v2.1 allows "request": "https://..."
                model.Url = Str(request) ?? throw new ImportException($"The request {label} must be an object or a URL text", $"{path}.request");
                model.QueryParams = Web.UrlUtilities.ParseQuery(Web.UrlUtilities.Split(model.Url).Query);
                break;
            case JsonObject:
                if (request["url"] is not (null or JsonValue or JsonObject))
                {
                    throw new ImportException($"The request {label} has a `url` that isn't text or an object", $"{path}.request.url");
                }

                model.Method = (Str(request["method"]) ?? "GET").ToUpperInvariant();
                model.Description = Description(request["description"]) ?? Description(item["description"]);
                model.Headers = ReadKeyValues(request["header"]);
                model.Auth = ReadAuth(request["auth"]) ?? AuthConfig.Inherit();
                ReadUrl(request["url"], model);
                ReadBody(request["body"], model);
                ReadProtocolProfile(item["protocolProfileBehavior"], model);
                break;
            default:
                throw new ImportException($"The request {label} must be an object or a URL text", $"{path}.request");
        }

        if (string.IsNullOrWhiteSpace(model.Url))
        {
            warnings?.Add(new ImportException($"The request {label} has no URL", $"{path}.request.url").Message
                + "; it was imported without one");
        }

        return model;
    }

    private static void ReadUrl(JsonNode? url, HttpRequestModel model)
    {
        switch (url)
        {
            case JsonValue:
                model.Url = Str(url) ?? "";
                model.QueryParams = Web.UrlUtilities.ParseQuery(Web.UrlUtilities.Split(model.Url).Query);
                break;

            case JsonObject:
                var raw = Str(url["raw"]);
                if (raw is null)
                {
                    // Rebuild from parts when "raw" is missing.
                    var protocol = Str(url["protocol"]);
                    var host = url["host"] is JsonArray h ? string.Join('.', h.Select(Str)) : Str(url["host"]) ?? "";
                    var path = url["path"] is JsonArray p ? string.Join('/', p.Select(s => s is JsonObject o ? Str(o["value"]) : Str(s))) : Str(url["path"]) ?? "";
                    var port = Str(url["port"]);
                    raw = (protocol is null ? "" : protocol + "://") + host + (port is null ? "" : ":" + port) + (path.Length > 0 ? "/" + path : "");
                }

                var query = ReadKeyValues(url["query"]);
                if (query.Count > 0)
                {
                    // The structured query (with disabled entries) is authoritative.
                    model.QueryParams = query;
                    raw = Web.UrlUtilities.WithQuery(raw, query);
                }
                else
                {
                    model.QueryParams = Web.UrlUtilities.ParseQuery(Web.UrlUtilities.Split(raw).Query);
                }
                model.Url = raw;
                model.PathVariables = ReadKeyValues(url["variable"]);
                break;
        }
    }

    private static void ReadBody(JsonNode? body, HttpRequestModel model)
    {
        if (body is not JsonObject || Flag(body["disabled"]) == true)
        {
            return;
        }

        switch (Str(body["mode"]))
        {
            case "raw":
                model.Body.Mode = BodyMode.Raw;
                model.Body.Raw = Str(body["raw"]) ?? "";
                // "text" is also what Postman writes when nothing was chosen, so the Content-Type header decides then.
                model.Body.RawLanguage = ParseRawLanguage(Str(Member(Member(body["options"], "raw"), "language"))) is { } language and not RawLanguage.Text
                    ? language
                    : GuessLanguage(model.Headers);
                break;
            case "urlencoded":
                model.Body.Mode = BodyMode.UrlEncoded;
                model.Body.UrlEncoded = ReadKeyValues(body["urlencoded"]);
                break;
            case "formdata":
                model.Body.Mode = BodyMode.FormData;
                model.Body.FormData = ReadKeyValues(body["formdata"]);
                // Text rows too: one switched to "File" later still holds the import's value.
                foreach (var field in model.Body.FormData)
                {
                    field.ImportedFile = new ImportedFile();
                }

                break;
            case "file":
                model.Body.Mode = BodyMode.Binary;
                model.Body.BinaryFilePath = Str(body["file"]?["src"]);
                if (model.Body.BinaryFilePath is not null)
                {
                    model.Body.ImportedBinaryFile = new ImportedFile();
                }

                break;
            default:
                model.Body.Mode = BodyMode.None;
                model.Body.UnsupportedJson = body.ToJsonString();
                break;
        }
    }

    private static RawLanguage GuessLanguage(List<KeyValueItem> headers)
    {
        var contentType = headers.FirstOrDefault(h => h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))?.Value ?? "";
        if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            return RawLanguage.Json;
        }

        if (contentType.Contains("xml", StringComparison.OrdinalIgnoreCase))
        {
            return RawLanguage.Xml;
        }

        if (contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            return RawLanguage.Html;
        }

        if (contentType.Contains("javascript", StringComparison.OrdinalIgnoreCase))
        {
            return RawLanguage.JavaScript;
        }

        return RawLanguage.Text;
    }

    private static void ReadProtocolProfile(JsonNode? behavior, HttpRequestModel model)
    {
        if (behavior is not JsonObject)
        {
            return;
        }

        if (Flag(behavior["followRedirects"]) is { } follow)
        {
            model.Settings.FollowRedirects = follow;
        }

        if (Flag(behavior["strictSSL"]) is { } strict)
        {
            model.Settings.VerifySsl = strict;
        }

        if (Flag(behavior["hermesDontSaveResponses"]) is { } dontSave)
        {
            model.Settings.DontSaveResponses = dontSave;
        }
    }

    internal static AuthConfig? ReadAuth(JsonNode? auth)
    {
        if (auth is not JsonObject)
        {
            return null;
        }

        var type = Str(auth["type"]);
        var config = new AuthConfig();
        switch (type)
        {
            case "noauth":
                config.Type = AuthType.None;
                break;
            case "basic":
                var basic = Attributes(auth["basic"]);
                config.Type = AuthType.Basic;
                config.Basic.Username = basic.GetValueOrDefault("username", "");
                config.Basic.Password = basic.GetValueOrDefault("password", "");
                break;
            case "bearer":
                config.Type = AuthType.Bearer;
                config.Bearer.Token = Attributes(auth["bearer"]).GetValueOrDefault("token", "");
                break;
            case "apikey":
                var apikey = Attributes(auth["apikey"]);
                config.Type = AuthType.ApiKey;
                config.ApiKey.Key = apikey.GetValueOrDefault("key", "");
                config.ApiKey.Value = apikey.GetValueOrDefault("value", "");
                config.ApiKey.AddTo = ParseApiKeyLocation(apikey.GetValueOrDefault("in"));
                break;
            case "oauth2":
                var o = Attributes(auth["oauth2"]);
                config.Type = AuthType.OAuth2;
                var grantType = ParseGrantType(o.GetValueOrDefault("grant_type"));
                config.OAuth2.GrantType = grantType.Grant;
                config.OAuth2.UsePkce = grantType.Pkce;
                config.OAuth2.AuthUrl = o.GetValueOrDefault("authUrl", "");
                config.OAuth2.AccessTokenUrl = o.GetValueOrDefault("accessTokenUrl", "");
                config.OAuth2.ClientId = o.GetValueOrDefault("clientId", "");
                config.OAuth2.ClientSecret = o.GetValueOrDefault("clientSecret", "");
                config.OAuth2.Scope = o.GetValueOrDefault("scope", "");
                config.OAuth2.State = o.GetValueOrDefault("state", "");
                config.OAuth2.Username = o.GetValueOrDefault("username", "");
                config.OAuth2.Password = o.GetValueOrDefault("password", "");
                config.OAuth2.AccessToken = o.GetValueOrDefault("accessToken", "");
                config.OAuth2.HeaderPrefix = o.GetValueOrDefault("headerPrefix", "Bearer");
                if (o.TryGetValue("redirect_uri", out var redirect) && redirect.Length > 0)
                {
                    config.OAuth2.RedirectUri = redirect;
                }

                config.OAuth2.ClientAuthentication = ParseClientAuthentication(o.GetValueOrDefault("client_authentication"));
                break;
            default:
                // Unsupported auth types (digest, hawk, aws, ...) degrade to none.
                config.Type = AuthType.None;
                break;
        }
        return config;
    }

    /// <summary>v2.1 stores auth params as [{key, value}], v2.0 as a plain object.</summary>
    private static Dictionary<string, string> Attributes(JsonNode? node)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        switch (node)
        {
            case JsonArray array:
                foreach (var a in array)
                {
                    if (Str(Member(a, "key")) is { } key)
                    {
                        result[key] = ValueString(Member(a, "value"));
                    }
                }

                break;
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    result[key] = ValueString(value);
                }

                break;
        }
        return result;
    }

    private static List<KeyValueItem> ReadKeyValues(JsonNode? node)
    {
        var list = new List<KeyValueItem>();
        if (node is not JsonArray array)
        {
            return list;
        }

        foreach (var kv in array)
        {
            if (kv is not JsonObject)
            {
                continue;
            }

            var isFile = Str(kv["type"]) == "file";
            var value = isFile
                ? kv["src"] switch
                {
                    JsonArray srcs => srcs.Count > 0 ? Str(srcs[0]) ?? "" : "",
                    var src => Str(src) ?? "",
                }
                : ValueString(kv["value"]);
            list.Add(new KeyValueItem
            {
                Key = Str(kv["key"]) ?? "",
                Value = value,
                Enabled = Flag(kv["disabled"]) != true,
                Description = Description(kv["description"]),
                Kind = isFile ? KeyValueKind.File : KeyValueKind.Text,
            });
        }
        return list;
    }
}
