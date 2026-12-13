namespace Cryoptix.Strategy.Data
{
    public interface IData
    {
        Task<List<Strategies.Strategy>> GetStrategiesAsync();
    }
}
