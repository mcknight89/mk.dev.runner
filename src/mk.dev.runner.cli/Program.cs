using System.Text;
using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            return Execute(args);
        }

        // One command, start to finish, as an exit code. The MCP server runs its tools through here too.
        public static int Execute(string[] args)
        {
            try
            {
                var a = CliArgs.Parse(args);
                Output.Init(a);
                return Commands.Run(a);
            }
            catch (RemoteError e)
            {
                Output.Note(e.Message);
                return e.Code;
            }
            catch (Exception e)
            {
                Output.Note(e.Message);
                return ExitCodes.Failed;
            }
        }
    }
}
