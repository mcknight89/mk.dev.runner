using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using mk.helpers;

namespace mk.dev.runner.core.Remote
{
    public sealed class RemoteServer : IDisposable
    {
        private readonly string _name;
        private readonly Func<JsonObject, JsonObject> _handle;
        private readonly CancellationTokenSource _stop = new();

        public RemoteServer(string name, Func<JsonObject, JsonObject> handle)
        {
            _name = name;
            _handle = handle;
        }

        public void Start()
        {
            Task.Run(ListenAsync);
        }

        private async Task ListenAsync()
        {
            var first = true;
            while (!_stop.IsCancellationRequested)
            {
                NamedPipeServerStream pipe;
                try
                {
                    pipe = Create(first);
                }
                catch when (first)
                {
                    // another program already owns the name
                    return;
                }
                catch
                {
                    await Task.Delay(1000);
                    continue;
                }
                first = false;
                try
                {
                    await pipe.WaitForConnectionAsync(_stop.Token);
                }
                catch (OperationCanceledException)
                {
                    pipe.Dispose();
                    return;
                }
                catch (IOException)
                {
                    // a client that went away before connecting; keep listening
                    pipe.Dispose();
                    continue;
                }
                _ = Task.Run(() => Serve(pipe));
            }
        }

        // only this Windows user can connect, never over the network
        private NamedPipeServerStream Create(bool first)
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            var options = PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None);
            return NamedPipeServerStreamAcl.Create(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                                                   PipeTransmissionMode.Byte, options, 0, 0, security);
        }

        private void Serve(NamedPipeServerStream pipe)
        {
            using (pipe)
            {
                try
                {
                    var line = RemotePipe.ReadLine(pipe, 10_000);
                    if (line == null)
                        return;
                    JsonObject reply;
                    try
                    {
                        reply = _handle(line.ParseJsonObject());
                    }
                    catch (RemoteError e)
                    {
                        reply = RemoteReply.Fail(e.Code, e.Message);
                    }
                    catch (Exception e)
                    {
                        reply = RemoteReply.Fail(ExitCodes.Failed, e.Message);
                    }
                    RemotePipe.WriteLine(pipe, reply);
                    pipe.WaitForPipeDrain();
                }
                catch (IOException) { }
                catch (RemoteError) { }
                catch (ObjectDisposedException) { }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
        }
    }
}
