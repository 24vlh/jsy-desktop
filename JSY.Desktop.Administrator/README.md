# JSY.Desktop.Administrator

The connection between a Windows application and its helper that works with the rights of an administrator. Both ends use this package. It has no window parts, so the helper stays one small file and can be trimmed. An application with [JSY.Desktop.Wpf](https://github.com/24vlh/jsy-desktop) has it already.

```csharp
// In the application. The digest is built in.
var helper = new AdministratorProgram(Path.Combine(AppContext.BaseDirectory, "Helper", "Disk Helper.exe"), Digest);
byte[] order = JsonSerializer.SerializeToUtf8Bytes(new Order("attach", 3), Json.Default.Order);
using var connection = await helper.Connect(window, only: order);
byte[] answer = await connection.Ask(order, job, stop);
```

```csharp
// The whole helper. Its manifest asks for requireAdministrator.
return await AdministratorProgram.Serve(args, async (request, work, stop) =>
{
    var order = JsonSerializer.Deserialize(request, Json.Default.Order);
    if (order is not { Task: "attach", Disk: >= 0 and < 100 }) throw new InvalidOperationException("The helper does not know this order.");
    work.Say("Attaching the disk");
    await Attach(order.Disk, stop);
    return [];
});
```

- `Connect` compares the file with the digest, holds it open until it runs, and refuses it when a library stands beside it. Then Windows asks the person. With `only` the permission is for this one request. Without it the helper takes several, one after another, and gives its rights back after ten minutes without one.
- `Ask` ends with the answer, with an `OperationCanceledException`, or with an `AdministratorException`. Its `Fault` says how: `Declined`, `Missing`, `Changed`, `NotAlone`, `Silent` and `Ended` mean that nothing was done. After `Lost` nobody knows, so look first. `Failed` has the words of the helper.
- Requests and answers are bytes, of 16 MB at most. They are on no command line and in no log. The helper wipes both after its work. The arrays in the application are yours to wipe. The message of an exception does reach the person and the log, so never quote the request in one.
- Build the helper for `net10.0-windows` as one trimmed file with .NET inside: `PublishSingleFile`, `SelfContained` and `PublishTrimmed`, without `IncludeNativeLibrariesForSelfExtract`. The digest then covers all that runs, and the program takes the libraries of Windows only from the folder of Windows. With NativeAOT add `<LinkerArg Include="/DEPENDENTLOADFLAG:0x800"/>`.
- This keeps out a file that somebody put into the folder. It can't protect a person from a program that already runs with their account and waits for the same Yes.
- The helper checks every request as if a stranger had sent it. The library cannot know what your application allows.
- `Starter` lets a test start the helper without the question of Windows, or say No.
