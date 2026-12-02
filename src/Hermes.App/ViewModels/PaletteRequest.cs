using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>A saved request with the collection and folders it is in, for the command palette.</summary>
public sealed record PaletteRequest(HttpRequestModel Request, string Path);
