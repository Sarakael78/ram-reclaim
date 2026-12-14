using System;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace RamReclaim
{
    internal static class StandardWorkloadProcess
    {
        private const uint QueryLimited = 0x1000;
        private const uint TokenQuery = 0x0008;
        private const int ResponseLimit = 1024 * 1024;

        internal static string Run(string executable, string worker, string request, int timeout)
        {
            uint shellId = WindowProcess(GetShellWindow());
            SecurityIdentifier shellUser = StandardProcessUser(shellId);
            string pipeName = "RamReclaim-" + Guid.NewGuid().ToString("N");
            string arguments = "-NoLogo -NoProfile -NonInteractive -File \"" + worker + "\" -PipeName " + pipeName;
            LaunchFromDesktop(shellId, executable, arguments);

            // Identification prevents the standard worker from impersonating the elevated client.
            using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification))
            {
                pipe.Connect(20000);
                uint serverId;
                if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out serverId)
                    || !shellUser.Equals(StandardProcessUser(serverId, executable)))
                    throw new InvalidOperationException("Could not verify the workload provider process.");

                using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true))
                    writer.WriteLine(request);
                var read = ReadResponse(pipe);
                if (!read.Wait(timeout))
                    throw new TimeoutException("The provider has not confirmed an outcome. Refresh before trying again.");
                return read.GetAwaiter().GetResult();
            }
        }

        internal static void OpenDesktopApp(string executable)
        {
            uint shellId = WindowProcess(GetShellWindow());
            StandardProcessUser(shellId);
            LaunchFromDesktop(shellId, executable, "", Path.GetDirectoryName(executable), 1);
        }

        internal static void OpenTextFile(string path)
        {
            uint shellId = WindowProcess(GetShellWindow());
            StandardProcessUser(shellId);
            string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            LaunchFromDesktop(shellId, notepad, "\"" + path + "\"", Path.GetDirectoryName(path), 1);
        }

        internal static void OpenWebAddress(string address)
        {
            Uri url;
            if (!Uri.TryCreate(address, UriKind.Absolute, out url) || url.Scheme != Uri.UriSchemeHttps)
                throw new ArgumentException("The web address must use HTTPS.", "address");

            uint shellId = WindowProcess(GetShellWindow());
            StandardProcessUser(shellId);
            LaunchFromDesktop(shellId, url.AbsoluteUri, "", null, 1);
        }

        private static void LaunchFromDesktop(uint shellId, string executable, string arguments,
            string directory = null, int showWindow = 0)
        {
            dynamic shell = null, windows = null, desktop = null, document = null, application = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
                windows = shell.Windows();
                object location = 0, root = null;
                int window = 0;
                const int desktopClass = 8;
                const int needDispatch = 1;
                desktop = windows.FindWindowSW(ref location, ref root, desktopClass, ref window, needDispatch);
                if (desktop == null || WindowProcess(new IntPtr(window)) != shellId)
                    throw new InvalidOperationException("Could not identify the interactive Windows Explorer desktop.");
                document = desktop.Document;
                application = document.Application;
                application.ShellExecute(executable, arguments, directory ?? Environment.SystemDirectory, "open", showWindow);
            }
            finally
            {
                Release(application);
                Release(document);
                Release(desktop);
                Release(windows);
                Release(shell);
            }
        }

        private static void Release(object instance)
        {
            if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
        }

        private static uint WindowProcess(IntPtr window)
        {
            uint processId;
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out processId) == 0)
                throw new InvalidOperationException("Windows Explorer must be open to run workload commands with standard permissions.");
            return processId;
        }

        private static SecurityIdentifier StandardProcessUser(uint processId, string executable = null)
        {
            using (var process = OpenProcess(QueryLimited, false, processId))
            {
                if (process.IsInvalid)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect the standard workload process.");

                if (executable != null)
                {
                    var image = new StringBuilder(1024);
                    int length = image.Capacity;
                    if (!QueryFullProcessImageName(process, 0, image, ref length)
                        || !string.Equals(image.ToString(), executable, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The workload connection did not come from Windows PowerShell.");
                }

                SafeAccessTokenHandle token;
                if (!OpenProcessToken(process, TokenQuery, out token))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not inspect the standard access token.");
                using (token)
                {
                    bool elevated;
                    if (!WindowsPrivilege.TryReadElevation(token.DangerousGetHandle(), out elevated) || elevated)
                        throw new InvalidOperationException("Could not confirm that the workload process uses standard permissions.");
                    using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
                    {
                        if (identity.User == null) throw new InvalidOperationException("The workload process account is unavailable.");
                        return identity.User;
                    }
                }
            }
        }

        private static async Task<string> ReadResponse(Stream source)
        {
            using (var output = new MemoryStream())
            {
                var block = new byte[4096];
                int count;
                while ((count = await source.ReadAsync(block, 0, block.Length).ConfigureAwait(false)) != 0)
                {
                    if (output.Length + count > ResponseLimit)
                        throw new InvalidOperationException("The workload response is too large.");
                    output.Write(block, 0, count);
                }
                if (output.Length == 0) throw new InvalidOperationException("The workload provider returned no result. Refresh and review its status.");
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint processId);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags,
            StringBuilder image, ref int length);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
    }
}
