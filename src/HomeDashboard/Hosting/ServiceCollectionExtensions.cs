using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Widgets.Alerts;
using HomeDashboard.Widgets.Calendar;
using HomeDashboard.Widgets.Consumption;
using HomeDashboard.Widgets.Electricity;
using HomeDashboard.Widgets.Plugs;
using HomeDashboard.Widgets.Prayer;
using HomeDashboard.Widgets.Reminders;
using HomeDashboard.Widgets.Shopping;
using HomeDashboard.Widgets.Today;
using HomeDashboard.Widgets.Transit;
using HomeDashboard.Widgets.Waste;
using HomeDashboard.Widgets.Weather;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Hosting;

internal static class ServiceCollectionExtensions
{
    private const string UserAgent = "HomeDashboard/1.0 (+self-hosted)";

    /// <summary>Scheduling, cache, push and shared services.</summary>
    public static IServiceCollection AddDashboardCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<HomeOptions>(configuration, HomeOptions.SectionName);
        services.AddValidatedOptions<RefreshOptions>(configuration, RefreshOptions.SectionName);
        services.AddValidatedOptions<DisplayOptions>(configuration, DisplayOptions.SectionName);
        services.AddValidatedOptions<StorageOptions>(configuration, StorageOptions.SectionName);
        services.AddValidatedOptions<NetworkAccessOptions>(configuration, NetworkAccessOptions.SectionName);
        services.AddSingleton<IValidateOptions<NetworkAccessOptions>, NetworkAccessOptionsValidator>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<HomeClock>();
        services.AddSingleton<IWidgetStore, WidgetStore>();
        services.AddSingleton<WidgetRefreshTrigger>();
        services.AddSingleton<IWidgetRefreshTrigger>(sp => sp.GetRequiredService<WidgetRefreshTrigger>());
        services.AddSingleton<IWidgetPublisher, SignalRWidgetPublisher>();
        services.AddHostedService<WidgetRefreshService>();

        services.AddSignalR();

        return services;
    }

    /// <summary>One provider per tile. Each is independent; remove a line to drop a tile.</summary>
    public static IServiceCollection AddDashboardWidgets(this IServiceCollection services, IConfiguration configuration)
    {
        return services
            .AddTodayWidget()
            .AddPrayerWidget(configuration)
            .AddTransitWidget(configuration)
            .AddWeatherWidget(configuration)
            .AddCalendarWidget(configuration)
            .AddElectricityPriceWidget(configuration)
            .AddConsumptionWidget(configuration)
            .AddPlugsWidget(configuration)
            .AddRemindersWidget()
            .AddShoppingListWidget()
            .AddWasteWidget(configuration)
            .AddAlertsWidget();
    }

    private static IServiceCollection AddTodayWidget(this IServiceCollection services) =>
        services.AddSingleton<IWidgetProvider, TodayProvider>();

    private static IServiceCollection AddPrayerWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<PrayerTimesOptions>(configuration, PrayerTimesOptions.SectionName);
        services.AddDashboardHttpClient<IPrayerTimesSource, IfisPrayerTimesSource>((sp, http) =>
            http.BaseAddress = sp.GetRequiredService<IOptions<PrayerTimesOptions>>().Value.Url);
        services.AddSingleton<AdhanFiles>();
        return services.AddSingleton<IWidgetProvider, PrayerProvider>();
    }

    private static IServiceCollection AddTransitWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<TransitOptions>(configuration, TransitOptions.SectionName);
        services.AddSingleton<IValidateOptions<TransitOptions>, TransitOptionsValidator>();
        services.AddDashboardHttpClient<ISlTransportClient, SlTransportClient>((sp, http) =>
            http.BaseAddress = sp.GetRequiredService<IOptions<TransitOptions>>().Value.BaseUrl);
        services.AddSingleton<SlSiteResolver>();
        services.AddSingleton<VehicleTracker>();
        return services.AddSingleton<IWidgetProvider, TransitProvider>();
    }

    private static IServiceCollection AddWeatherWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<WeatherOptions>(configuration, WeatherOptions.SectionName);
        services.AddDashboardHttpClient<ISmhiClient, SmhiClient>((sp, http) =>
            http.BaseAddress = sp.GetRequiredService<IOptions<WeatherOptions>>().Value.BaseUrl);
        return services.AddSingleton<IWidgetProvider, WeatherProvider>();
    }

    private static IServiceCollection AddCalendarWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<CalendarOptions>(configuration, CalendarOptions.SectionName);
        services.AddDashboardHttpClient<ICalendarFeedSource, HttpCalendarFeedSource>((_, _) => { });
        return services.AddSingleton<IWidgetProvider, CalendarProvider>();
    }

    private static IServiceCollection AddElectricityPriceWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<ElectricityPriceOptions>(configuration, ElectricityPriceOptions.SectionName);
        services.AddDashboardHttpClient<IElectricityPriceClient, ElprisClient>((sp, http) =>
            http.BaseAddress = sp.GetRequiredService<IOptions<ElectricityPriceOptions>>().Value.BaseUrl);
        return services.AddSingleton<IWidgetProvider, ElectricityPriceProvider>();
    }

    private static IServiceCollection AddConsumptionWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<ConsumptionOptions>(configuration, ConsumptionOptions.SectionName);
        services.AddSingleton<IValidateOptions<ConsumptionOptions>, ConsumptionOptionsValidator>();

        // Strategy chosen by configuration; add a case (and a client) for each new meter type.
        var source = configuration.GetSection(ConsumptionOptions.SectionName).Get<ConsumptionOptions>()?.Source ?? ConsumptionSourceKind.None;
        switch (source)
        {
            case ConsumptionSourceKind.HomeWizard:
                services.AddDashboardHttpClient<IConsumptionSource, HomeWizardP1Source>((sp, http) =>
                    http.BaseAddress = new Uri($"http://{sp.GetRequiredService<IOptions<ConsumptionOptions>>().Value.HomeWizardHost}/"));
                break;
            default:
                services.AddSingleton<IConsumptionSource, NotConfiguredConsumptionSource>();
                break;
        }

        services.AddSingleton<IMeterHistoryStore, JsonFileMeterHistoryStore>();
        return services.AddSingleton<IWidgetProvider, ConsumptionProvider>();
    }

    private static IServiceCollection AddPlugsWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<PlugOptions>(configuration, PlugOptions.SectionName);
        services.AddSingleton<TuyaDiscovery>();
        services.AddSingleton<ITuyaDiscovery>(sp => sp.GetRequiredService<TuyaDiscovery>());
        services.AddHostedService(sp => sp.GetRequiredService<TuyaDiscovery>());
        services.AddSingleton<IPlugClient, TuyaPlugClient>();
        services.AddSingleton<IPlugEnergyStore, JsonFilePlugEnergyStore>();
        services.AddSingleton<PlugsProvider>();
        return services.AddSingleton<IWidgetProvider>(sp => sp.GetRequiredService<PlugsProvider>());
    }

    private static IServiceCollection AddRemindersWidget(this IServiceCollection services)
    {
        services.AddSingleton<IReminderStore, JsonFileReminderStore>();
        return services.AddSingleton<IWidgetProvider, RemindersProvider>();
    }

    private static IServiceCollection AddShoppingListWidget(this IServiceCollection services)
    {
        services.AddSingleton<IShoppingListStore, JsonFileShoppingListStore>();
        return services.AddSingleton<IWidgetProvider, ShoppingListProvider>();
    }

    private static IServiceCollection AddWasteWidget(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<WasteOptions>(configuration, WasteOptions.SectionName);

        var source = configuration.GetSection(WasteOptions.SectionName).Get<WasteOptions>()?.Source ?? WasteSourceKind.Manual;
        switch (source)
        {
            case WasteSourceKind.Srv:
                services.AddDashboardHttpClient<IWasteScheduleSource, SrvWasteScheduleSource>((sp, http) =>
                    http.BaseAddress = sp.GetRequiredService<IOptions<WasteOptions>>().Value.Srv.BaseUrl);
                break;
            default:
                services.AddSingleton<IWasteScheduleSource, ManualWasteScheduleSource>();
                break;
        }

        return services.AddSingleton<IWidgetProvider, WasteProvider>();
    }


    private static IServiceCollection AddAlertsWidget(this IServiceCollection services)
    {
        services.AddSingleton<IAlertRule, TransitAlertRule>();
        services.AddSingleton<IAlertRule, ElectricityAlertRule>();
        services.AddSingleton<IAlertRule, WeatherAlertRule>();
        services.AddSingleton<IAlertRule, HouseholdAlertRule>();
        return services.AddSingleton<IWidgetProvider, AlertsProvider>();
    }

    private static void AddValidatedOptions<TOptions>(this IServiceCollection services, IConfiguration configuration, string section)
        where TOptions : class =>
        services.AddOptions<TOptions>()
            .Bind(configuration.GetSection(section))
            .ValidateDataAnnotations()
            .ValidateOnStart();

    /// <summary>
    /// Registers <typeparamref name="TClient"/> as a singleton over a named client with the standard retry,
    /// circuit-breaker and timeout pipeline. Providers are singletons, so the handler is long-lived and DNS
    /// changes are picked up through <see cref="SocketsHttpHandler.PooledConnectionLifetime"/> instead of
    /// handler rotation (the documented pattern for long-lived clients).
    /// </summary>
    private static void AddDashboardHttpClient<TClient, TImplementation>(
        this IServiceCollection services,
        Action<IServiceProvider, HttpClient> configure)
        where TClient : class
        where TImplementation : class, TClient
    {
        var name = typeof(TClient).Name;
        services.AddHttpClient(name, (sp, http) =>
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
                configure(sp, http);
            })
            .UseSocketsHttpHandler((handler, _) => handler.PooledConnectionLifetime = TimeSpan.FromMinutes(5))
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .AddStandardResilienceHandler(options =>
            {
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(15);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(40);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
            });

        services.AddSingleton<TClient>(sp =>
            ActivatorUtilities.CreateInstance<TImplementation>(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(name)));
    }
}
