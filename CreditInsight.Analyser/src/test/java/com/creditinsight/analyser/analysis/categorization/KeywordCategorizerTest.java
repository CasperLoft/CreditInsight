package com.creditinsight.analyser.analysis.categorization;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.CsvSource;

class KeywordCategorizerTest {
    private final KeywordCategorizer categorizer = new KeywordCategorizer();

    @ParameterizedTest(name = "{0} {1} / {2} -> {3}")
    @CsvSource(delimiter = '|', textBlock = """
            DEBIT  | LeoVegas Gaming plc        | LEOVEGAS.DK MALTA                       | GAMBLING
            CREDIT | LeoVegas Gaming plc        | LEOVEGAS UDBETALING                     | GAMBLING_WINNINGS
            DEBIT  | Hillside (Sports) GP Ltd   | BET365 GIBRALTAR                        | GAMBLING
            DEBIT  | Trannel International Ltd  | UNIBET.DK                               | GAMBLING
            DEBIT  | Danske Spil A/S            | BS DANSKE SPIL LOTTO ABONNEMENT         | GAMBLING
            DEBIT  | Trustly Group AB           | TRUSTLY *MRGREEN.DK                     | GAMBLING
            DEBIT  | Trustly Group AB           | TRUSTLY *ZALANDO.DK                     | UNKNOWN
            DEBIT  | Welcomeon ApS              | WELCOMEON BOOKING                       | UNKNOWN
            DEBIT  | Lowell Danmark A/S         | BS LOWELL AFDRAG                        | DEBT_COLLECTION
            DEBIT  | Gældsstyrelsen             | INDBETALING GÆLDSSTYRELSEN              | DEBT_COLLECTION
            CREDIT | Lowell Danmark A/S         | TILBAGEBETALING                         | UNKNOWN
            CREDIT | Nordlys Logistik ApS       | LØN NORDLYS LOGISTIK APS                | INCOME_SALARY
            CREDIT | Mikkel Sørensen            | Overført fra Lønkonto                   | UNKNOWN
            DEBIT  | Mikkel Sørensen            | LØN TIL FERIE                           | UNKNOWN
            CREDIT | Udbetaling Danmark         | BØRNE- OG UNGEYDELSE UDBETALING DANMARK | INCOME_PUBLIC_BENEFIT
            DEBIT  | REMA 1000 TRØJBORG         | REMA 1000 TRØJBORG                      | UNKNOWN
            """)
    void categorizesKnownPatternsAndLeavesTheRestUnknown(
            TransactionDirection direction, String counterparty, String description, Category expected) {
        var transaction = new Transaction("tx-1", "account-a", null, 100, "DKK", direction,
                null, null, null, counterparty, List.of(description));

        assertThat(categorizer.categorize(List.of(transaction))).singleElement()
                .satisfies(result -> {
                    assertThat(result.transaction()).isSameAs(transaction);
                    assertThat(result.category()).isEqualTo(expected);
                });
    }
}
