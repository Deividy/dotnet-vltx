using System.Text;
using DotnetVltx;
using DotnetVltx.Cli;

// The vltx CLI. VLTX_FILE, VLTX_KEY_FILE and VLTX_PASSPHRASE can be in the .env of the current directory.
Console.OutputEncoding = Encoding.UTF8;
DotEnv.Config();

return Cli.Run(args);
