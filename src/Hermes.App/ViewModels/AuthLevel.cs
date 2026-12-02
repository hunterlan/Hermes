using Hermes.Core.Models.Auth;

namespace Hermes.App.ViewModels;

/// <summary>One level in the auth inheritance chain: a collection, a folder or the item itself, with its own auth.</summary>
public sealed record AuthLevel(string Kind, string Name, AuthConfig Auth);
