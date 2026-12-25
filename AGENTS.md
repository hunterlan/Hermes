# Hermes

## Tech stack
- .NET 10
- Avalonia UI

If avalonia-docs MCP is available, use it when you need additional information related to Avalonia UI.

## Coding instructions

- Use descriptive names for variables and methods.
- Follow the Avalonia UI coding conventions.
- Each class, record, enum must have own file, unless they are private and used by other class.
- Aim for files under 250-300 lines. Consider splitting any file over 500 lines.
- Never use `partial` to make a file shorter; it is only for generated code. Move one job into a class of its own instead.
- Fields of the class/record must be above methods.
- Prefer to return class over tuples.
- Prefer constant variables over magic numbers.
- Avoid using Func<T> since it is hard to read and maintain.
- Static class: pure functions only; no files, network, environment, clock, randomness or mutable state.
- Code that needs any of these is a service: an instance class with constructor injection, registered in `App.axaml.cs` (singleton unless owned by a window or tab). Never a static `Instance`.
- Add an interface only for a second implementation or a failure tests can't produce with the real class.
- Data types compute only from their own values and plain arguments; they never call services.

## UI instructions

- Follow [docs/design.md](docs/design.md): colours, sizes and icons come from tokens, never literal values.
- A value without a token gets one in `Themes/Sizes.axaml` (and in the guide) in the same change.

## Testing instructions

Before commiting, use `dotnet test` to make sure all tests pass.

## Commit instructions

- Line shouldn't exceed 72 characters.
- Commit message must follow conventional commit specification
- Do not include Claude-Session info into commit body
- You may include yourself as co-author to be transparence in usage of AI
- For fix and hotfix commits, body message must have section "Problem:" and "Solution:" each having no more than 3 lines.
