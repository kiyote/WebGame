// This file is used by Code Analysis to maintain SuppressMessage
// attributes that are applied to this project.
// Project-level suppressions either have no target or are given
// a specific target and scoped to a namespace, type, member, etc.

using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage( "Performance", "CA1812:An internal (assembly-level) type is never instantiated.", Justification = "Analysis does not understand Dependency Injection.", Scope = "module" )]
[assembly: SuppressMessage( "Maintainability", "CA1515:Consider making public types internal", Justification = "Test fixtures are intentionally public.", Scope = "module" )]
[assembly: SuppressMessage( "Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores separate test subjects from expected behavior.", Scope = "module" )]
[assembly: SuppressMessage( "Usage", "CA2234:Pass system uri objects instead of strings", Justification = "Relative string URLs keep HTTP integration tests concise.", Scope = "module" )]
