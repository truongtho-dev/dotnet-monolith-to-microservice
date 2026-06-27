using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PDX.Core.Ddd;
using PDX.Core.ServiceBus;

namespace PDX.Booking;

public static class DependencyInjection
{
    public static IServiceCollection AddBookingInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Persistence — Phase 1: own DbContext, SHARED legacy DB (PdxDb), reusing dbo tables.
        services.AddDbContext<BookingDbContext>(o => o.UseSqlServer(configuration.GetConnectionString("PdxDb")));
        services.AddScoped<DomainEventRunner>();

        // The consume-side commit+publish seam for this service IS its own DbContext (its SaveChangesAsync
        // already runs domain events + publishes-after-commit).
        services.AddScoped<IPublishingSaveChanges>(sp => sp.GetRequiredService<BookingDbContext>());

        // Convention-based scans over the Booking assemblies — no per-type wiring.
        var bookingAssemblies = new[]
        {
            typeof(BookingDbContext).Assembly,    // PDX.Booking.Infras (repositories, type configs)
            typeof(IBookingAppService).Assembly,  // PDX.Booking.AppService (app services, event handlers)
        };
        services.AddRepositories(bookingAssemblies);          // IRepository<T> impls -> specific interfaces
        services.AddAppServices(bookingAssemblies);           // IAppService impls
        services.AddDomainEventHandlers(bookingAssemblies);   // IDomainEventHandler<T> impls
        services.AddValidatorsFromAssemblyContaining<CreateBookingRequestValidator>();
        services.AddAutoMapper(bookingAssemblies);            // AutoMapper profiles (BookingProfile)

        // Shared Azure Service Bus transport (client, publisher, initializer, options, scoped event store,
        // integration-event handlers, hosted consumer). Topic/subscription/subscribed-events from config.
        services.AddServiceBusTransport(configuration, bookingAssemblies);

        return services;
    }
}
