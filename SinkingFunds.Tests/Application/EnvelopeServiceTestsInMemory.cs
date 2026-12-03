using SinkingFunds.Application.Abstractions;
using Xunit;
using SinkingFunds.Domain.Entities;
using SinkingFunds.Application.Services;

namespace SinkingFunds.Tests.Application
{
    public class EnvelopeServiceTestsInMemory
    {
        private FakeEnvelopeRepository _repo;
        private EnvelopeService _service;
       
        public EnvelopeServiceTestsInMemory()
        {
            _repo = new FakeEnvelopeRepository();
            _service = new EnvelopeService(_repo);
        }

        private class FakeEnvelopeRepository : IEnvelopeRepository
        {
            public void Delete(Guid id, string userId)
            {
                throw new NotImplementedException();
            }
            public IEnumerable<Envelope> GetAll(string userId)
            {
                throw new NotImplementedException();
            }

            List<Envelope> tempList = new List<Envelope>();
            public void Add(Envelope envelope)
            {
                tempList.Add(envelope);
            }

            public void Save(Envelope envelope, string userId)
            {
                throw new NotImplementedException();
            }

            public Envelope GetById(Guid id, string userId)
            {
                foreach (var envelope in tempList)
                {
                    if (envelope.Id == id)
                    {
                        return envelope;
                    }
                }

                throw new KeyNotFoundException(
                    $"Envelope with Id '{id}' was not found."
                );
            }

        }

        [Fact]
        public void DepositToEnvelope_LoadsById_AndCallsDeposit()
        {
            //arrange
            Envelope carFund = new Envelope("Car Fund", "123");
            _repo.Add(carFund);
            string despoitDescription = "weekly 20 dollar contribution";
            decimal depositAmount = 20;
            DateTime depositDate = DateTime.Now;

            //act
            _service.DepositToEnvelope(carFund.Id, despoitDescription, depositAmount, depositDate, "21");

            //assert
            Envelope returnedEnvelope = _repo.GetById(carFund.Id, "123");
            Assert.Equal(20m, returnedEnvelope.GetAmount());


        }

        [Fact]
        public void WithdrawFromEnvelope_LoadsById_AndCallsWithdraw()
        {
            //arrange
            Envelope houseFund = new Envelope("House Fund", "123");
            _repo.Add(houseFund);
            string despoitDescription = "monthly 100 dollar contribution";
            decimal depositAmount = 100;
            DateTime depositDate = DateTime.Now;
            _service.DepositToEnvelope(houseFund.Id, despoitDescription, depositAmount, depositDate, "123");
            string withdrawDescription = "20 dollar emergency withdrawal";
            decimal withdrawAmount = 20;
            DateTime withdrawDate = DateTime.Now;

            //act
            _service.WithdrawFromEnvelope(houseFund.Id, withdrawDescription, withdrawAmount, withdrawDate, "123");

            //assert
            Envelope returnedEnvelope = _repo.GetById(houseFund.Id, "123");
            Assert.Equal(80m, returnedEnvelope.GetAmount());

        }
    }
}
