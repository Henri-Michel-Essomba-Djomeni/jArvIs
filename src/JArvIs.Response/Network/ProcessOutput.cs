namespace JArvIs.Response.Network;

public sealed record ProcessOutput(int ExitCode, string StandardOutput, string StandardError);