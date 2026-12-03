using Microsoft.Data.Sqlite;
using SinkingFunds.Application.Abstractions;
using SinkingFunds.Domain.Entities;
using SinkingFunds.Domain.Enums;
using System;
using System.Collections.Generic;

namespace SinkingFunds.Infrastructure.Adapters
{
    public class SqliteEnvelopeRepository : IEnvelopeRepository
    {
        private readonly string _connectionString;

        public SqliteEnvelopeRepository(string connectionString)
        {
            _connectionString = connectionString;
        }

        private SqliteConnection CreateConnection() 
        {
            SqliteConnection newConnection = new SqliteConnection(_connectionString);
            return newConnection;
        }

        public Envelope GetById(Guid id, string userId)
        {
            using SqliteConnection currConnection = CreateConnection();
            currConnection.Open();

            // Lookup the target envelope based off its ID
            string lookupEnvelope = "SELECT * FROM Envelopes WHERE Id = @Id AND UserId = @UserId";

            using SqliteCommand lookupEnvelopeCmd = currConnection.CreateCommand();
            lookupEnvelopeCmd.CommandText = lookupEnvelope;
            lookupEnvelopeCmd.Parameters.AddWithValue("@Id", id.ToString());
            lookupEnvelopeCmd.Parameters.AddWithValue("@UserId", userId);

            using SqliteDataReader reader = lookupEnvelopeCmd.ExecuteReader();

            if (!reader.Read())
            {
                throw new KeyNotFoundException(
                    $"Envelope with Id '{id}' was not found."
                );
            }

            // Read core Envelope fields from DB
            string name =
                reader.GetString(reader.GetOrdinal("Name"));

            bool isActive =
                reader.GetInt32(reader.GetOrdinal("IsActive")) == 1;

            int targetAmountOrdinal =
                reader.GetOrdinal("TargetAmount");

            decimal? targetAmount =
                reader.IsDBNull(targetAmountOrdinal)
                    ? null
                    : Convert.ToDecimal(
                        reader.GetDouble(targetAmountOrdinal)
                    );

            int ruleAmountOrdinal =
                reader.GetOrdinal("RuleAmount");

            decimal? ruleAmount =
                reader.IsDBNull(ruleAmountOrdinal)
                    ? null
                    : Convert.ToDecimal(
                        reader.GetDouble(ruleAmountOrdinal)
                    );

            int ownerUserIdOrdinal =
    reader.GetOrdinal("UserId");

            string? ownerUserId =
                reader.IsDBNull(ownerUserIdOrdinal)
                    ? null
                    : reader.GetString(ownerUserIdOrdinal);

            // Rehydrate the Envelope
            Envelope returnedEnvelope =
                new Envelope(
                    id,
                    name,
                    isActive,
                    targetAmount,
                    ownerUserId
                );

            // MVP assumption:
            // Any stored RuleAmount represents a monthly contribution.
            if (ruleAmount.HasValue)
            {
                RecurringRule recurringRule =
                    new RecurringRule(
                        frequency: 1,
                        unit: FrequencyUnits.Months,
                        ruleAmount: ruleAmount.Value,
                        nextDueDate: DateTime.Today.AddMonths(1)
                    );

                returnedEnvelope.SetRecurringRule(recurringRule);
            }

            reader.Close();

            // Retrieve Transactions and rehydrate the Envelope's transaction collection
            string retrieveTransactionsDb =
                "SELECT * FROM Transactions WHERE EnvelopeId = @Id";

            using SqliteCommand retrieveTransactionsCommand =
                currConnection.CreateCommand();

            retrieveTransactionsCommand.CommandText =
                retrieveTransactionsDb;

            retrieveTransactionsCommand.Parameters.AddWithValue(
                "@Id",
                id.ToString()
            );

            using SqliteDataReader transactionReader =
                retrieveTransactionsCommand.ExecuteReader();

            while (transactionReader.Read())
            {
                Guid transactionId =
                    Guid.Parse(
                        transactionReader.GetString(
                            transactionReader.GetOrdinal("Id")
                        )
                    );

                string transactionDescription =
                    transactionReader.GetString(
                        transactionReader.GetOrdinal("Description")
                    );

                decimal transactionAmount =
                    Convert.ToDecimal(
                        transactionReader.GetDouble(
                            transactionReader.GetOrdinal("Amount")
                        )
                    );

                TransactionType transactionType =
                    Enum.Parse<TransactionType>(
                        transactionReader.GetString(
                            transactionReader.GetOrdinal("Direction")
                        )
                    );

                DateTime transactionDate =
                    DateTime.Parse(
                        transactionReader.GetString(
                            transactionReader.GetOrdinal("OccurredOn")
                        )
                    );

                Transaction newTransaction =
                    new Transaction(
                        transactionId,
                        transactionDescription,
                        transactionAmount,
                        transactionType,
                        transactionDate
                    );

                returnedEnvelope.AddExistingTransaction(
                    newTransaction
                );
            }

            return returnedEnvelope;
        }


        public void Save(Envelope envelope, string userId)
        {
            using SqliteConnection connection = CreateConnection();
            connection.Open();

            using SqliteTransaction dbTransaction = connection.BeginTransaction();
            string envelopeId = envelope.Id.ToString();

            try
            {
                // 1. Confirm that this envelope belongs to the signed-in user.
                using SqliteCommand checkOwner = connection.CreateCommand();
                checkOwner.Transaction = dbTransaction;
                checkOwner.CommandText =
                    "SELECT * FROM Envelopes WHERE Id = @EnvelopeId AND UserId = @UserId";
                checkOwner.Parameters.AddWithValue("@EnvelopeId", envelopeId);
                checkOwner.Parameters.AddWithValue("@UserId", userId);

                using (SqliteDataReader reader = checkOwner.ExecuteReader())
                {
                    if (!reader.Read())
                    {
                        throw new KeyNotFoundException($"Envelope '{envelopeId}' was not found.");
                    }
                }

                // 2. Update the envelope's fields to match in memory's.
                using SqliteCommand updateEnvelope = connection.CreateCommand();
                updateEnvelope.Transaction = dbTransaction;
                updateEnvelope.CommandText = """
            UPDATE Envelopes
            SET Name = @Name,
                IsActive = @IsActive,
                TargetAmount = @TargetAmount,
                RuleAmount = @RuleAmount
            WHERE Id = @EnvelopeId AND UserId = @UserId
            """;

                updateEnvelope.Parameters.AddWithValue("@EnvelopeId", envelopeId);
                updateEnvelope.Parameters.AddWithValue("@UserId", userId);
                updateEnvelope.Parameters.AddWithValue("@Name", envelope.Name);
                updateEnvelope.Parameters.AddWithValue("@IsActive", envelope.IsActive ? 1 : 0);
                updateEnvelope.Parameters.AddWithValue(
                    "@TargetAmount",
                    envelope.TargetAmount.HasValue ? envelope.TargetAmount.Value : DBNull.Value);

                var recurringRule = envelope.GetRecurringRule();
                updateEnvelope.Parameters.AddWithValue(
                    "@RuleAmount",
                    recurringRule != null ? recurringRule.RuleAmount : DBNull.Value);

                if (updateEnvelope.ExecuteNonQuery() != 1)
                {
                    throw new KeyNotFoundException($"Envelope '{envelopeId}' was not found.");
                }

                // 3. Remove this envelope's previously saved transaction history.
                using SqliteCommand deleteTransactions = connection.CreateCommand();
                deleteTransactions.Transaction = dbTransaction;
                deleteTransactions.CommandText =
                    "DELETE FROM Transactions WHERE EnvelopeId = @EnvelopeId";
                deleteTransactions.Parameters.AddWithValue("@EnvelopeId", envelopeId);
                deleteTransactions.ExecuteNonQuery();

                // 4. Write the history currently held by the envelope.
                foreach (var transaction in envelope.GetTransactions())
                {
                    using SqliteCommand insert = connection.CreateCommand();
                    insert.Transaction = dbTransaction;
                    insert.CommandText = """
                INSERT INTO Transactions
                    (Id, Description, Amount, Direction, OccurredOn, EnvelopeId)
                VALUES
                    (@Id, @Description, @Amount, @Direction, @OccurredOn, @EnvelopeId)
                """;

                    insert.Parameters.AddWithValue("@Id", transaction.Id.ToString());
                    insert.Parameters.AddWithValue("@Description", transaction.Description);
                    insert.Parameters.AddWithValue("@Amount", transaction.Amount);
                    insert.Parameters.AddWithValue("@Direction", transaction.Direction.ToString());
                    insert.Parameters.AddWithValue("@OccurredOn", transaction.OccurredOn.ToString());
                    insert.Parameters.AddWithValue("@EnvelopeId", envelopeId);
                    insert.ExecuteNonQuery();
                }

                dbTransaction.Commit();
            }
            catch
            {
                dbTransaction.Rollback();
                throw;
            }
        }


        public void Add(Envelope envelope)
        {
            using SqliteConnection currConnection = CreateConnection();
            currConnection.Open();

            // Create a new DB entry with this envelope's persisted fields
            string insertCommand =
         "INSERT INTO Envelopes " +
         "(Id, Name, IsActive, TargetAmount, RuleAmount, UserId) " +
         "VALUES (@Id, @Name, @IsActive, @TargetAmount, @RuleAmount, @UserId)";

            using SqliteCommand commandObj = currConnection.CreateCommand();
            commandObj.CommandText = insertCommand;

            commandObj.Parameters.AddWithValue("@Id", envelope.Id.ToString());
            commandObj.Parameters.AddWithValue("@Name", envelope.Name);
            commandObj.Parameters.AddWithValue("@IsActive", envelope.IsActive ? 1 : 0);

            commandObj.Parameters.AddWithValue(
                "@TargetAmount",
                envelope.TargetAmount.HasValue
                    ? envelope.TargetAmount.Value
                    : DBNull.Value
            );

            RecurringRule? recurringRule = envelope.GetRecurringRule();

            commandObj.Parameters.AddWithValue(
                "@RuleAmount",
                recurringRule != null
                    ? recurringRule.RuleAmount
                    : DBNull.Value
            );

            if (string.IsNullOrWhiteSpace(envelope.OwnerUserId))
            {
                throw new ArgumentException(
                    "A new envelope must have an owner.",
                    nameof(envelope));
            }

            commandObj.Parameters.AddWithValue(
                "@UserId",
                envelope.OwnerUserId);

            commandObj.ExecuteNonQuery();

            // Insert the envelope's transactions based on the in-memory version
            foreach (var transaction in envelope.GetTransactions())
            {
                string insertTransactions =
                    "INSERT INTO Transactions " +
                    "(Id, Description, Amount, Direction, OccurredOn, EnvelopeId) " +
                    "VALUES (@Id, @Description, @Amount, @Direction, @OccurredOn, @EnvelopeId)";

                using SqliteCommand transactionInserts = currConnection.CreateCommand();
                transactionInserts.CommandText = insertTransactions;

                transactionInserts.Parameters.AddWithValue("@Id", transaction.Id.ToString());
                transactionInserts.Parameters.AddWithValue("@Description", transaction.Description);
                transactionInserts.Parameters.AddWithValue("@Amount", transaction.Amount);
                transactionInserts.Parameters.AddWithValue("@Direction", transaction.Direction.ToString());
                transactionInserts.Parameters.AddWithValue("@OccurredOn", transaction.OccurredOn.ToString());
                transactionInserts.Parameters.AddWithValue("@EnvelopeId", envelope.Id.ToString());

                transactionInserts.ExecuteNonQuery();
            }
        }

        public IEnumerable<Envelope> GetAll(string userId)
        {
            List<Guid> envelopeIds = new List<Guid>();

            using (SqliteConnection currConnection = CreateConnection())
            {
                currConnection.Open();

                string getAllCommand = "SELECT Id FROM Envelopes WHERE UserId = @UserId";
                using SqliteCommand commandObj = currConnection.CreateCommand();
                commandObj.CommandText = getAllCommand;
                commandObj.Parameters.AddWithValue("@UserId", userId);

                using SqliteDataReader envelopesReader = commandObj.ExecuteReader();

                while (envelopesReader.Read())
                {
                    Guid envelopeId = Guid.Parse(
                        envelopesReader.GetString(envelopesReader.GetOrdinal("Id"))
                    );

                    envelopeIds.Add(envelopeId);
                }
            }

            List<Envelope> envelopesList = new List<Envelope>();

            foreach (Guid envelopeId in envelopeIds)
            {
                Envelope fullEnvelope = GetById(envelopeId, userId);
                envelopesList.Add(fullEnvelope);
            }

            return envelopesList;
        }

        public void Delete(Guid envelopeId, string userId)
        {
            using SqliteConnection connection = CreateConnection();
            connection.Open();

            using SqliteTransaction dbTransaction = connection.BeginTransaction();
            string id = envelopeId.ToString();

            try
            {
                // Check that the envelope belongs to this user before deleting anything.
                using SqliteCommand checkOwner = connection.CreateCommand();
                checkOwner.Transaction = dbTransaction;
                checkOwner.CommandText =
                    "SELECT * FROM Envelopes WHERE Id = @EnvelopeId AND UserId = @UserId";
                checkOwner.Parameters.AddWithValue("@EnvelopeId", id);
                checkOwner.Parameters.AddWithValue("@UserId", userId);

                using (SqliteDataReader reader = checkOwner.ExecuteReader())
                {
                    if (!reader.Read())
                    {
                        throw new KeyNotFoundException($"Envelope '{id}' was not found.");
                    }
                }

                // Delete the envelope's deposits and withdrawals.
                using SqliteCommand deleteTransactions = connection.CreateCommand();
                deleteTransactions.Transaction = dbTransaction;
                deleteTransactions.CommandText =
                    "DELETE FROM Transactions WHERE EnvelopeId = @EnvelopeId";
                deleteTransactions.Parameters.AddWithValue("@EnvelopeId", id);
                deleteTransactions.ExecuteNonQuery();

                // Delete the envelope itself.
                using SqliteCommand deleteEnvelope = connection.CreateCommand();
                deleteEnvelope.Transaction = dbTransaction;
                deleteEnvelope.CommandText =
                    "DELETE FROM Envelopes WHERE Id = @EnvelopeId AND UserId = @UserId";
                deleteEnvelope.Parameters.AddWithValue("@EnvelopeId", id);
                deleteEnvelope.Parameters.AddWithValue("@UserId", userId);

                if (deleteEnvelope.ExecuteNonQuery() != 1)
                {
                    throw new KeyNotFoundException($"Envelope '{id}' was not found.");
                }

                dbTransaction.Commit();
            }
            catch
            {
                dbTransaction.Rollback();
                throw;
            }
        }
    }
}
