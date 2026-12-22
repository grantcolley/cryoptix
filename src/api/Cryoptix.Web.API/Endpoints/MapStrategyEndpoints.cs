using Cryoptix.Strategy.Command;
using Cryoptix.Strategy.Controller;
using Cryoptix.Strategy.Data;
using Cryoptix.Strategy.State;
using Cryoptix.Market.Data;
using Cryoptix.Web.API.Constants;
using Cryoptix.Web.API.Notification;
using Microsoft.AspNetCore.Mvc;

namespace Cryoptix.Web.API.Endpoints
{
    internal static class MapStrategyEndpoints
    {
        /// <summary>
        /// Executes the map strategy api operation.
        /// </summary>
        /// <param name="app">The app value.</param>
        /// <returns>The map strategy api result.</returns>
        public static IEndpointRouteBuilder MapStrategyApi(this IEndpointRouteBuilder app)
        {
            var appGroup = app.MapGroup("/strategy");

            appGroup.MapGet("/strategies", GetStrategies);
            appGroup.MapGet("/status", GetStatus);
            appGroup.MapPost("/start", StartStrategy);
            appGroup.MapPost("/update", UpdateStrategy);
            appGroup.MapPost("/stop", StopStrategy);

            appGroup.MapHub<NotificationHub>("/subscribe")
                .RequireAuthorization(Claims.CRYOPTIX_CLIENT_ID, Claims.CRYOPTIX_USER_CLAIM);

            return app;
        }

        private static async Task<IResult> GetStrategies(IData data)
        {
            return Results.Ok(await data.GetStrategiesAsync());
        }

        private static async Task<IResult> GetStatus(
            IStrategyController strategyController,
            IData data,
            [FromServices] IReadOnlyList<Credentials> credentials)
        {
            StrategyStatus status = strategyController.GetStatus();
            bool isIdle = status.StrategyState == StrategyState.Idle;
            return Results.Ok(new StrategyStatus
            {
                StrategyState = status.StrategyState,
                StrategyProcessorType = status.StrategyProcessorType,
                Strategy = status.Strategy,
                AvailableStrategies = isIdle
                    ? await data.GetStrategiesAsync()
                    : [],
                AvailableProfiles = isIdle
                    ? credentials
                        .Where(credential => !string.IsNullOrWhiteSpace(credential.Profile))
                        .Select(credential => credential.Profile!)
                        .OrderBy(profile => profile, StringComparer.OrdinalIgnoreCase)
                        .ToList()
                    : [],
                Message = status.Message
            });
        }

        private static async Task<IResult> StartStrategy(
            Strategy.Strategies.Strategy strategy,
            IStrategyController strategyController,
            CancellationToken ct)
        {
            StrategyCommandResult result = await strategyController.StartAsync(strategy, ct);

            return result.Success
                ? Results.Accepted("/strategy/status", new { message = result.Message })
                : Results.Problem(
                    title: result.Title,
                    detail: result.Message,
                    statusCode: result.StatusCode);
        }

        private static async Task<IResult> UpdateStrategy(
            Strategy.Strategies.Strategy strategy,
            IStrategyController strategyController,
            CancellationToken ct)
        {
            StrategyCommandResult result = await strategyController.UpdateAsync(strategy, ct);

            return result.Success
                ? Results.Accepted("/strategy/status", new { message = result.Message })
                : Results.Problem(
                    title: result.Title,
                    detail: result.Message,
                    statusCode: result.StatusCode);
        }

        private static async Task<IResult> StopStrategy(
            IStrategyController strategyController,
            CancellationToken ct)
        {
            StrategyCommandResult result = await strategyController.StopAsync(ct);

            return result.Success
                ? Results.Accepted("/strategy/status", new { message = result.Message })
                : Results.Problem(
                    title: result.Title,
                    detail: result.Message,
                    statusCode: result.StatusCode);
        }
    }
}
