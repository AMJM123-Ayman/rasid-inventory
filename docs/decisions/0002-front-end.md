# 0002. Server-rendered MVC screens, no SPA

Date: 2026-12-16
Status: Accepted

## Context
The screens are forms and tables for three roles (owner, storekeeper, accountant), in Arabic and English. The only live part is a low-stock alert.

## Decision
Build the screens with ASP.NET Core MVC (controllers and Razor views) in the Web project, with plain CSS and a little JavaScript for the SignalR alert. The same project exposes the JSON API under `/api/v1`.

## Alternatives considered
- React or Angular: a second build, a second language and a separate auth story, for screens that do not need client-side state.
- Blazor Server: I already used it in Bookly; MVC shows the other common .NET stack.

## Consequences
One deployable app. Arabic/English uses `IStringLocalizer` and resource files on the server. Rich client interactions stay small and hand-written.
