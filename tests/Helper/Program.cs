using System.Text;
using Jsy.Desktop;

// It changes nothing. It says which rights it has, or waits until it is stopped.
return await AdministratorProgram.Serve(args, async (request, work, stop) =>
{
    switch (Encoding.UTF8.GetString(request))
    {
        case "which rights":
            work.Say("Looking at the rights");
            work.Report(1, 1, "rights");
            return Encoding.UTF8.GetBytes(Environment.IsPrivilegedProcess ? "administrator" : "usual");
        case "wait":
            work.Say("Waiting");
            await Task.Delay(Timeout.Infinite, stop);
            return [];
        default: throw new InvalidOperationException("The helper does not know this request.");
    }
});
