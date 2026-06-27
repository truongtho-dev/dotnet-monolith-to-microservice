using AutoMapper;
using PDX.Api.Modules.Booking;

namespace PDX.Api.Mapping;

public sealed class BookingProfile : Profile
{
    public BookingProfile()
    {
        // Status (enum) -> string and Items collection are mapped by convention.
        CreateMap<Booking, BookingView>();
        CreateMap<BookingItem, BookingItemView>();
    }
}
