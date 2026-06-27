namespace PDX.Core.Application;

// Marker for application services. Lets DI register them by convention (scan + register against their
// own interface) instead of wiring each one by hand.
public interface IAppService
{
}
