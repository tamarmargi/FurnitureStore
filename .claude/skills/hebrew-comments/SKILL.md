---
name: hebrew-comments
description: Add a short Hebrew comment above every function and method that was added or changed in the current changes (C# and TypeScript). Use at the end of a turn that changed code, before committing, or when the user asks for Hebrew comments.
---

# Hebrew comments on functions

Every function and method that was **added or changed** in the current uncommitted changes gets one short comment in Hebrew that says what it does. Code that was not touched is left alone.

## Steps

1. Find the changed code: `git diff --name-only` and `git diff --name-only --staged`, plus untracked files from `git status --porcelain -uall`. Keep only `.cs` and `.ts` files. Skip generated files: `Migrations/`, `*.Designer.cs`, `obj/`. Test files (`*Tests.cs`, `*.spec.ts`) are included.
2. In each file, find the functions and methods inside the changed lines: C# methods, constructors with logic, and local functions; TypeScript functions, class methods, and exported arrow functions.
3. Add or update the comment directly above each one:
   - **C#:** an XML doc summary, so it also shows in IntelliSense:
     ```csharp
     /// <summary>מחזיר עמוד אחד של מוצרים לפי הסינון והמיון, בלי לטעון את כל הטבלה.</summary>
     public async Task<PagedResult<ProductCardDto>> SearchAsync(ProductQueryParameters p, CancellationToken ct)
     ```
   - **TypeScript:** a one-line JSDoc:
     ```ts
     /** בונה את פרמטרי השאילתה מהטופס ומבטל בקשה קודמת כשהחיפוש משתנה. */
     ```
4. How to write the comment:
   - One sentence, Hebrew, up to about 120 characters.
   - Say **what** the function does and anything non-obvious (returns null when…, throws when…, runs in one transaction). Do not repeat the function name or describe each line.
   - Technical terms stay in English when that is how they are known: DTO, rowVersion, Cache, Endpoint.
   - If a correct comment already exists and the function's behavior did not change, leave it. If the behavior changed, update the comment.
   - An existing English `<param>`, `<returns>` or `<exception>` tag stays; the `<summary>` becomes Hebrew.
5. Change comments only. Never change code, formatting, or names in this step.
6. Report in one line how many functions were commented, in how many files.
