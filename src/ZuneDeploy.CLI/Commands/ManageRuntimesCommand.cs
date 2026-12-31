using ZuneDeploy.XNA.Data;

namespace ZuneDeploy.CLI.Commands;

public static class ManageRuntimesCommand {
    public static void Run() {
        foreach (var container in new RuntimeCollection()) {
            Console.WriteLine();
            Console.WriteLine(container.ToString());
        }
    }
}
