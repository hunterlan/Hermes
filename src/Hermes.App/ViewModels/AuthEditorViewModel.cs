using CommunityToolkit.Mvvm.ComponentModel;
using Hermes.Core.Auth;
using Hermes.Core.Models.Auth;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

public sealed partial class AuthEditorViewModel : ObservableObject, IDisposable
{
    private static readonly Option<AuthType> InheritOption = new("Inherit auth from parent", AuthType.Inherit);

    internal static readonly Option<AuthType>[] BaseTypes =
    [
        new("No Auth", AuthType.None),
        new("Basic Auth", AuthType.Basic),
        new("Bearer Token", AuthType.Bearer),
        new("API Key", AuthType.ApiKey),
        new("OAuth 2.0", AuthType.OAuth2),
    ];

    private static readonly IReadOnlySet<string> EditedFields = EditedFieldAttribute.NamesOn(typeof(AuthEditorViewModel));

    private readonly IAuthEditorContext _context;
    private bool _loading;

    /// <param name="openBrowser">Opens a URL in the system browser; false when none could be launched.</param>
    /// <param name="context">The tab that owns the editor. Asked for its values only when they are needed, so it may still be under construction.</param>
    public AuthEditorViewModel(OAuth2Service oauth, BrowserOpener openBrowser, TextCopier copyText, IAuthEditorContext context,
        bool allowInherit, TimeProvider? timeProvider = null)
    {
        _context = context;
        OAuth = new OAuth2EditorViewModel(oauth, openBrowser, copyText, context, timeProvider ?? TimeProvider.System);
        OAuth.Changed += RaiseChanged;
        OAuth.FailureActionRequested += (_, args) => FailureActionRequested?.Invoke(this, args);
        Types = allowInherit ? [InheritOption, .. BaseTypes] : BaseTypes;
        SelectedType = allowInherit ? InheritOption : BaseTypes[0];
        SelectedApiKeyLocation = ApiKeyLocations[0];
    }

    /// <summary>The OAuth 2.0 fields and the token; shown when <see cref="IsOAuth2"/>.</summary>
    public OAuth2EditorViewModel OAuth { get; }

    public IReadOnlyList<Option<AuthType>> Types { get; }

    public IReadOnlyList<Option<ApiKeyLocation>> ApiKeyLocations { get; } =
        [new("Header", ApiKeyLocation.Header), new("Query Params", ApiKeyLocation.Query)];

    /// <summary>
    /// Raised for a next step this editor can't carry out itself: opening the request's settings or the app's. The tab
    /// that owns the editor handles it, in the same place as the next steps of a response.
    /// </summary>
    public event EventHandler<RequestFailureActionEventArgs>? FailureActionRequested;

    /// <summary>Asks the OAuth 2.0 form to put the cursor in <paramref name="field"/>.</summary>
    public void RequestFocus(AuthEditorField field) => OAuth.RequestFocus(field);

    public IReadOnlyList<InheritanceChainNode> Chain
    {
        get
        {
            var source = _context.ChainSource();
            return AuthInheritance.Chain(source.OuterLevels, new AuthLevel(source.Kind, source.Name, ToModel()));
        }
    }

    public IReadOnlyList<AuthOverride> Overrides =>
        _context.ContainedItems() is { } items ? AuthInheritance.Usage(items).Overrides : [];

    public bool HasOverrides => Overrides.Count > 0;

    public string? UsageSummary
    {
        get
        {
            if (_context.ContainedItems() is not { } items)
            {
                return null;
            }

            var usage = AuthInheritance.Usage(items);
            var used = usage.Inheriting == 1 ? "Used by 1 request" : $"Used by {usage.Inheriting} requests";
            var overrideCount = usage.Overrides.Count;
            return overrideCount == 0 ? $"{used}." : $"{used}. {overrideCount} {(overrideCount == 1 ? "overrides" : "override")}.";
        }
    }

    public event Action? Changed;

    [ObservableProperty, EditedField]
    [NotifyPropertyChangedFor(nameof(IsInherit))]
    [NotifyPropertyChangedFor(nameof(IsNone))]
    [NotifyPropertyChangedFor(nameof(IsBasic))]
    [NotifyPropertyChangedFor(nameof(IsBearer))]
    [NotifyPropertyChangedFor(nameof(IsApiKey))]
    [NotifyPropertyChangedFor(nameof(IsOAuth2))]
    [NotifyPropertyChangedFor(nameof(TypeDescription))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(Chain))]
    public partial Option<AuthType> SelectedType { get; set; }

    [ObservableProperty, EditedField] public partial string BasicUsername { get; set; } = "";
    [ObservableProperty, EditedField] public partial string BasicPassword { get; set; } = "";
    [ObservableProperty, EditedField] public partial string BearerToken { get; set; } = "";
    [ObservableProperty, EditedField] public partial string ApiKeyKey { get; set; } = "";
    [ObservableProperty, EditedField] public partial string ApiKeyValue { get; set; } = "";
    [ObservableProperty, EditedField] public partial Option<ApiKeyLocation> SelectedApiKeyLocation { get; set; }

    /// <summary>Masks <see cref="BearerToken"/> in the form until revealed or focused.</summary>
    public SensitiveValueViewModel BearerTokenSecret { get; } = CreateSecret();

    /// <summary>Masks <see cref="ApiKeyValue"/> in the form until revealed or focused.</summary>
    public SensitiveValueViewModel ApiKeyValueSecret { get; } = CreateSecret();

    public bool IsInherit => SelectedType.Value == AuthType.Inherit;
    public bool IsNone => SelectedType.Value == AuthType.None;
    public bool IsBasic => SelectedType.Value == AuthType.Basic;
    public bool IsBearer => SelectedType.Value == AuthType.Bearer;
    public bool IsApiKey => SelectedType.Value == AuthType.ApiKey;
    public bool IsOAuth2 => SelectedType.Value == AuthType.OAuth2;

    public string TypeDescription => SelectedType.Value switch
    {
        AuthType.Inherit => InheritedDescription,
        AuthType.None => "This request does not use any authorization.",
        AuthType.Basic => "The authorization header will be automatically generated when you send the request.",
        AuthType.Bearer => "The authorization header will be automatically generated when you send the request.",
        AuthType.ApiKey => "The key-value pair is added as a header or query param when you send the request.",
        AuthType.OAuth2 => "The access token is sent in the Authorization header. Use \"Get New Access Token\" to obtain one.",
        _ => "",
    };

    public string InheritedDescription
    {
        get
        {
            if (_context.ResolveInheritedAuth() is not { } effective)
            {
                return "This request is using the authorization of its parent.";
            }

            var source = effective.InheritedFrom is null ? "its parent" : $"\"{effective.InheritedFrom}\"";
            var label = BaseTypes.FirstOrDefault(t => t.Value == effective.Auth.Type)?.Label ?? "No Auth";
            return $"This request is using {label} from {source}.";
        }
    }

    /// <summary>One line for the collapsed Auth section, e.g. "Inherited · OAuth 2.0 from Payments API".</summary>
    public string Summary
    {
        get
        {
            if (!IsInherit)
            {
                return SelectedType.Label;
            }

            if (_context.ResolveInheritedAuth() is not { } effective)
            {
                return "Inherited";
            }

            var label = BaseTypes.FirstOrDefault(t => t.Value == effective.Auth.Type)?.Label ?? "No Auth";
            return effective.InheritedFrom is null ? $"Inherited · {label}" : $"Inherited · {label} from {effective.InheritedFrom}";
        }
    }

    public void RefreshInherited()
    {
        OnPropertyChanged(nameof(TypeDescription));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Chain));
        OnPropertyChanged(nameof(Overrides));
        OnPropertyChanged(nameof(HasOverrides));
        OnPropertyChanged(nameof(UsageSummary));
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName is { } name && EditedFields.Contains(name))
        {
            Changed?.Invoke();
        }
    }

    private void RaiseChanged() => Changed?.Invoke();

    // A token failure belongs to the OAuth settings it came from, not to whatever is picked next.
    partial void OnSelectedTypeChanged(Option<AuthType> value) => OAuth.ClearFailure();

    public void Load(AuthConfig auth)
    {
        _loading = true;
        SelectedType = Types.FirstOrDefault(t => t.Value == auth.Type) ?? Types[0];
        BasicUsername = auth.Basic.Username;
        BasicPassword = auth.Basic.Password;
        BearerToken = auth.Bearer.Token;
        ApiKeyKey = auth.ApiKey.Key;
        ApiKeyValue = auth.ApiKey.Value;
        SelectedApiKeyLocation = ApiKeyLocations.First(l => l.Value == auth.ApiKey.AddTo);
        OAuth.Load(auth.OAuth2);
        _loading = false;
    }

    public AuthConfig ToModel() => new()
    {
        Type = SelectedType.Value,
        Basic = new BasicAuth { Username = BasicUsername, Password = BasicPassword },
        Bearer = new BearerAuth { Token = BearerToken },
        ApiKey = new ApiKeyAuth { Key = ApiKeyKey, Value = ApiKeyValue, AddTo = SelectedApiKeyLocation.Value },
        OAuth2 = OAuth.ToModel(),
    };

    partial void OnBearerTokenChanged(string value) => UpdateSecret(BearerTokenSecret, value);

    partial void OnApiKeyValueChanged(string value) => UpdateSecret(ApiKeyValueSecret, value);

    /// <summary>Masks every revealed credential again, for when the user leaves the tab.</summary>
    public void HideRevealedValues()
    {
        BearerTokenSecret.Hide();
        ApiKeyValueSecret.Hide();
        OAuth.HideRevealedValues();
    }

    private static SensitiveValueViewModel CreateSecret() => new("", isSensitive: false, copyText: null);

    /// <summary>
    /// A credential typed in is masked. One that only names variables (e.g. "{{token}}") shows no secret, so it stays
    /// readable.
    /// </summary>
    private static void UpdateSecret(SensitiveValueViewModel secret, string value)
    {
        secret.Value = value;
        secret.IsSensitive = !VariableResolver.IsOnlyVariables(value);
    }

    /// <summary>Cancels a token request in progress, which also stops the callback listener and frees its port.</summary>
    public void Dispose() => OAuth.Dispose();
}
