# Treetop

Stay on top of your ever branching product versions.

Treetop fetches your builds from Azure DevOps and starts the version you choose. It is an [Otterwerk](https://github.com/otterwerk) app for Windows.

**This is an early preview.** The window works with made-up sample data: nothing is downloaded, started or deleted yet.

## What the first version will do

- Download new pipeline runs on their own, filtered by pipeline, branch and run tag.
- List the versions on your PC, grouped by release line, and start or switch with one click.
- Start your programs in the right order and stop them again.

## Build it

With the .NET 10 SDK:

```
dotnet run --project src/Treetop
dotnet test --solution Treetop.slnx
```
