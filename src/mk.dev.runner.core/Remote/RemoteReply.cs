using System.Text.Json.Nodes;
using mk.helpers;

namespace mk.dev.runner.core.Remote
{
    public static class RemoteReply
    {
        public static JsonObject Ok(JsonObject? data = null)
        {
            var reply = data ?? new JsonObject();
            reply["ok"] = true;
            return reply;
        }

        public static JsonObject Fail(int code, string error)
        {
            return new JsonObject { ["ok"] = false, ["code"] = code, ["error"] = error };
        }

        // Throws the reply's error, so callers only see successful replies.
        public static JsonObject Check(JsonObject reply)
        {
            if (reply["ok"].ReadBool() == true)
                return reply;
            throw new RemoteError(reply["code"].ReadInt() ?? ExitCodes.Failed, reply["error"].ReadString() ?? "Dev Runner reported a problem.");
        }
    }
}
