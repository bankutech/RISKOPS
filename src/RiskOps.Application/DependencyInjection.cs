using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using RiskOps.Application.Abstractions;
using RiskOps.Application.Services;

namespace RiskOps.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddRiskOpsApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddScoped<IFacilityAccessService, FacilityAccessService>();
        return services;
    }
}
