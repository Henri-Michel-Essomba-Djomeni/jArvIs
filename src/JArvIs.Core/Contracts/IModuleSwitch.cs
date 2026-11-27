namespace JArvIs.Core.Contracts;

public interface IModuleSwitch
{
    bool IsEnabled(string moduleCode);   // "D01" à "D12", lu dans modules.json
}