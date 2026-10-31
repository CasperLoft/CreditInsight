package com.creditinsight.analyser.input;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analyser.analysis.model.Transaction;
import java.math.BigDecimal;
import java.nio.charset.StandardCharsets;
import java.time.LocalDate;
import java.util.List;
import org.junit.jupiter.api.Test;

class EnableBankingTransactionParserTest {
    private final EnableBankingTransactionParser parser = new EnableBankingTransactionParser();

    @Test
    void mapsTransactionsAcrossAccountsAndPages() throws Exception {
        String json;
        try (var fixture = getClass().getResourceAsStream("/synthetic-transactions.json")) {
            json = new String(fixture.readAllBytes(), StandardCharsets.UTF_8);
        }
        List<Transaction> transactions = parser.parse(json);

        assertThat(transactions).hasSize(4);
        assertThat(transactions.get(0)).isEqualTo(new Transaction("account-a", "ref-1", 0, 0,
                new BigDecimal("123.45"), "DKK", "DBIT", LocalDate.parse("2026-01-02"),
                LocalDate.parse("2026-01-01"), LocalDate.parse("2026-01-03"),
                List.of("Overførsel, konto nr. 12345678", "Synthetic")));
        assertThat(transactions.get(1).entryReference()).isNull();
        assertThat(transactions.get(1).transactionIndex()).isEqualTo(1);
        assertThat(transactions.get(1).remittanceInformation()).isEmpty();
        assertThat(transactions.get(1).bookingDate()).isNull();
        assertThat(transactions.get(2).entryReference()).isNull();
        assertThat(transactions.get(2).pageIndex()).isEqualTo(1);
        assertThat(transactions.get(2).remittanceInformation()).isEmpty();
        assertThat(transactions.get(3).accountId()).isEqualTo("account-b");
        assertThat(transactions.get(3).pageIndex()).isEqualTo(1);
        assertThat(transactions.get(3).entryReference()).isEqualTo("ref-4");
    }

    @Test
    void acceptsEmptyTransactions() {
        assertThat(parser.parse("""
                {"accounts":[{"accountId":"a","rawProviderResponsePages":[{"transactions":[]}]}]}
                """)).isEmpty();
    }

    @Test
    void rejectsInvalidInputWithoutIncludingItsContents() {
        assertInvalid("{secret", "valid JSON");
        assertInvalid("{}", "accounts");
        assertInvalid("{\"accounts\":[{\"accountId\":\" \",\"rawProviderResponsePages\":[]}]}", "accountId");
        assertInvalid(payload("{\"transaction_amount\":{\"amount\":\"secret\",\"currency\":\"DKK\"},\"credit_debit_indicator\":\"DBIT\"}"), "amount");
        assertInvalid(payload("{\"transaction_amount\":{\"amount\":\"1\",\"currency\":\"DKK\"},\"credit_debit_indicator\":\"DBIT\",\"booking_date\":\"2026-02-30\"}"), "booking_date");
        assertInvalid(payload("{\"transaction_amount\":{\"amount\":\"1\",\"currency\":\"DKK\"},\"credit_debit_indicator\":\"OTHER\"}"), "credit_debit_indicator");
        assertInvalid(payload("{\"transaction_amount\":{\"amount\":\"1\",\"currency\":\"DKK\"},\"credit_debit_indicator\":\"DBIT\",\"remittance_information\":[1]}"), "remittance_information");
    }

    private void assertInvalid(String json, String message) {
        assertThatThrownBy(() -> parser.parse(json)).isInstanceOf(TransactionParsingException.class)
                .hasMessageContaining(message).hasMessageNotContaining("secret");
    }

    private String payload(String transaction) {
        return "{\"accounts\":[{\"accountId\":\"a\",\"rawProviderResponsePages\":[{\"transactions\":[" + transaction + "]}]}]}";
    }
}
