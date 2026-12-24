namespace backend.Business;

public static class Person2ServiceExtensions
{
    public static IServiceCollection AddPerson2Services(this IServiceCollection services)
    {
        services.AddHttpClient();
        services.AddSingleton<IPiiRedactorService, PiiRedactorService>();
        services.AddSingleton<IGuideIndexService, GuideIndexService>();
        services.AddSingleton<IPlanParserService, PlanParserService>();
        services.AddScoped<IPlanWorkflowService, PlanWorkflowService>();
        services.AddSingleton<IHuStudentAuthService, HuStudentAuthService>();

        services.AddHttpClient<IHuPortalService, HuPortalService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(25);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SmartRegistrationAdvisor/1.0");
        });

        services.AddHttpClient<IAiAdvisorService, AiAdvisorService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(20);
        });

        return services;
    }
}
