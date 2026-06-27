using AutoMapper;

namespace PDX.Booking;

public sealed class BookingProfile : Profile
{
    public BookingProfile()
    {
        CreateMap<Booking, BookingView>();
        CreateMap<BookingItem, BookingLineView>();
    }
}
