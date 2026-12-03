using SinkingFunds.Domain.Entities;


namespace SinkingFunds.Application.Abstractions
{
    public interface IEnvelopeRepository
    {
         void Add(Envelope envelope);

         Envelope GetById(Guid lookupId, string userId);

        void Save(Envelope envelope, string userId);

        IEnumerable<Envelope> GetAll(string userId);

        void Delete(Guid id, string userId);

    }
}
