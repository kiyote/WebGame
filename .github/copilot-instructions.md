# Copilot instructions

- In C# code, prefer overloads over optional parameters with default values.
  Shorter overloads should forward directly to the longest overload, passing
  the defaults explicitly. Keep the implementation in the longest overload.
- In C# code, use block-bodied methods instead of expression-bodied methods,
  even for single statements.
- In C# classes and structs, use explicit constructors rather than primary
  constructors. Store constructor dependencies in private readonly fields.
  Positional records are fine.
- Give application behavior classes an interface, including internal helpers.
  Register implementations with dependency injection and inject the interface
  into consumers instead of constructing the implementation directly. Reuse
  framework interfaces where applicable. DTOs, records, static utilities,
  and framework entry points do not need application interfaces.
- After login, build all client UI in PixiJS as part of the scene. Use HTML
  elements only when strictly necessary.
