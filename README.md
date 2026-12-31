# Treetop

Stay on top of your ever branching product versions.

Treetop fetches your builds from Azure DevOps and starts the version you choose. It is an [Otterwerk](https://github.com/otterwerk) app for Windows.

**This is new and not yet tried on a real product.**

## What it does

- Downloads new pipeline runs on its own, filtered by pipeline, branch and run tag.
- Lists the versions on your PC, grouped by release line, and starts or switches with one click.
- Can keep a fixed folder, such as `C:\Product`, linked to the running version.
- Lets a release line differ: change, add or switch off single steps and changes, and keep the rest from the default.
- Starts your programs in the right order and stops them again, with Ctrl+C for command lines.
- Unpacks zips in zips, and before each start sets values in JSON files, replaces text in files such as those in ProgramData, sets registry values, copies your own files over the build or runs your script.
- Shares its rules and start order with colleagues in a setup file.

## Set it up

1. Install `Treetop-x.y.z-x64.msi` from the [releases](https://github.com/otterwerk/Treetop/releases). It is not signed, so Windows SmartScreen warns on first run.
2. Under Settings, paste the address of your Azure DevOps project and a personal access token with "Build: Read".
3. Add a rule under Auto download and your programs under Start order.

## Build it

With the .NET 10 SDK:

```
dotnet run --project src/Treetop
dotnet test --solution Treetop.slnx
```
