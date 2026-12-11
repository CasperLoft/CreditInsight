package com.creditinsight.analyser.analysis.categorization;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.categorization.v1.CategorySource;
import com.creditinsight.categorization.v1.MerchantCategory;
import com.creditinsight.categorization.v1.MerchantLabel;
import java.time.LocalDate;
import java.util.List;
import org.junit.jupiter.api.Test;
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
            DEBIT  | Østbo Boligforening        | BS HUSLEJE ØSTBO BOLIGFORENING          | HOUSING_RENT
            DEBIT  | Vejle Kommune              | BS SFO-BETALING VEJLE KOMMUNE           | CHILDCARE
            DEBIT  | Topdanmark                 | BS TOPDANMARK BILFORSIKRING             | INSURANCE
            DEBIT  | 3F                         | BS 3F A-KASSE OG FAGFORENING            | INSURANCE
            DEBIT  | Norlys                     | BS NORLYS EL                            | UTILITIES
            DEBIT  | Call me                    | BS CALL ME                              | UTILITIES
            DEBIT  | Andel Energi               | BS ANDEL ENERGI                         | UTILITIES
            DEBIT  | Ukendt                     | BS FORENINGSKONTINGENT                  | UNKNOWN
            DEBIT  | Elgiganten                 | ELGIGANTEN                              | UNKNOWN
            DEBIT  | Netto                      | KØB HUSLEJE-BOG                         | UNKNOWN
            DEBIT  | Midttrafik                 | MIDTTRAFIK PENDLERKORT                  | TRANSPORT_FIXED
            CREDIT | Norlys                     | BS NORLYS EL                            | UNKNOWN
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

    @Test
    void pairsMirroredTransfersBetweenTheApplicantsOwnAccounts() {
        var out = dated("out", "savings", TransactionDirection.DEBIT, 200_000, 10);
        var in = dated("in", "salary", TransactionDirection.CREDIT, 200_000, 11);
        var sameAccount = dated("same", "salary", TransactionDirection.CREDIT, 50_000, 10);
        var sameAccountOut = dated("same-out", "salary", TransactionDirection.DEBIT, 50_000, 10);
        var tooLate = dated("late", "savings", TransactionDirection.DEBIT, 70_000, 1);
        var tooLateIn = dated("late-in", "salary", TransactionDirection.CREDIT, 70_000, 5);
        var otherAmount = dated("other", "savings", TransactionDirection.DEBIT, 199_999, 10);

        var result = categorizer.categorize(List.of(out, in, sameAccount, sameAccountOut, tooLate, tooLateIn,
                otherAmount));

        assertThat(result).extracting(r -> r.category()).containsExactly(
                Category.TRANSFER_OWN_ACCOUNT, Category.TRANSFER_OWN_ACCOUNT, Category.UNKNOWN, Category.UNKNOWN,
                Category.UNKNOWN, Category.UNKNOWN, Category.UNKNOWN);
    }

    @Test
    void pairsEachTransactionOnceWithTheNearestDate() {
        var out = dated("out", "savings", TransactionDirection.DEBIT, 200_000, 10);
        var far = dated("far", "salary", TransactionDirection.CREDIT, 200_000, 7);
        var near = dated("near", "salary", TransactionDirection.CREDIT, 200_000, 10);

        assertThat(categorizer.categorize(List.of(out, far, near))).extracting(r -> r.category()).containsExactly(
                Category.TRANSFER_OWN_ACCOUNT, Category.UNKNOWN, Category.TRANSFER_OWN_ACCOUNT);
    }

    @Test
    void neverPairsTransactionsThatAlreadyHaveACategory() {
        var stake = new Transaction("stake", "salary", null, 50_000, "DKK", TransactionDirection.DEBIT,
                LocalDate.of(2026, 10, 1), null, null, "LeoVegas Gaming plc", List.of("LEOVEGAS.DK"));
        var in = dated("in", "savings", TransactionDirection.CREDIT, 50_000, 0);

        assertThat(categorizer.categorize(List.of(stake, in))).extracting(r -> r.category())
                .containsExactly(Category.GAMBLING, Category.UNKNOWN);
    }

    private static Transaction dated(String id, String account, TransactionDirection direction, long amountMinor,
                                     int day) {
        return new Transaction(id, account, null, amountMinor, "DKK", direction, LocalDate.of(2026, 10, 1).plusDays(day),
                null, null, null, List.of("Overførsel"));
    }

    @ParameterizedTest(name = "{0} {1} -> {2}")
    @CsvSource(delimiter = '|', textBlock = """
            DEBIT  | MERCHANT_LABEL_GROCERY_RETAILER        | GROCERIES
            DEBIT  | MERCHANT_LABEL_FOOD_SERVICE            | RESTAURANTS_AND_TAKEAWAY
            DEBIT  | MERCHANT_LABEL_MOTOR_FUEL_RETAILER     | TRANSPORT_VARIABLE
            DEBIT  | MERCHANT_LABEL_EV_CHARGING_PROVIDER    | TRANSPORT_VARIABLE
            DEBIT  | MERCHANT_LABEL_GAMBLING_OPERATOR       | GAMBLING
            CREDIT | MERCHANT_LABEL_GAMBLING_OPERATOR       | GAMBLING_WINNINGS
            DEBIT  | MERCHANT_LABEL_DEBT_COLLECTION_AGENCY  | DEBT_COLLECTION
            DEBIT  | MERCHANT_LABEL_AIR_CARRIER             | LEISURE_AND_TRAVEL
            DEBIT  | MERCHANT_LABEL_LODGING_PROVIDER        | LEISURE_AND_TRAVEL
            DEBIT  | MERCHANT_LABEL_AUTO_RENTAL_PROVIDER    | LEISURE_AND_TRAVEL
            DEBIT  | MERCHANT_LABEL_UTILITY_PROVIDER        | UTILITIES
            CREDIT | MERCHANT_LABEL_GROCERY_RETAILER        | UNKNOWN
            CREDIT | MERCHANT_LABEL_DEBT_COLLECTION_AGENCY  | UNKNOWN
            DEBIT  | MERCHANT_LABEL_UNKNOWN                 | UNKNOWN
            """)
    void categorizesFromTheMerchantLabel(TransactionDirection direction, MerchantLabel label, Category expected) {
        assertThat(categorizer.categorize(List.of(labelled("tx-1", direction, label, "SYNTHETIC MERCHANT"))))
                .singleElement().satisfies(result -> assertThat(result.category()).isEqualTo(expected));
    }

    @Test
    void fallsBackToKeywordsWhenTheLabelIsUnknown() {
        var rent = labelled("rent", TransactionDirection.DEBIT, MerchantLabel.MERCHANT_LABEL_UNKNOWN,
                "BS HUSLEJE ØSTBO BOLIGFORENING");

        assertThat(categorizer.categorize(List.of(rent))).extracting(r -> r.category())
                .containsExactly(Category.HOUSING_RENT);
    }

    @Test
    void theMerchantLabelTakesPrecedenceOverKeywords() {
        // The text would match the BS utility pattern, but the MCC says grocery retailer.
        var shop = labelled("shop", TransactionDirection.DEBIT, MerchantLabel.MERCHANT_LABEL_GROCERY_RETAILER,
                "BS NORLYS EL");

        assertThat(categorizer.categorize(List.of(shop))).extracting(r -> r.category())
                .containsExactly(Category.GROCERIES);
    }

    @Test
    void neverPairsTransactionsCategorizedByTheirMerchantLabel() {
        var stake = labelled("stake", TransactionDirection.DEBIT, MerchantLabel.MERCHANT_LABEL_GAMBLING_OPERATOR,
                "SYNTHETIC MERCHANT");
        var in = dated("in", "savings", TransactionDirection.CREDIT, 100, 0);

        assertThat(categorizer.categorize(List.of(stake, in))).extracting(r -> r.category())
                .containsExactly(Category.GAMBLING, Category.UNKNOWN);
    }

    private static Transaction labelled(String id, TransactionDirection direction, MerchantLabel label,
                                        String description) {
        var merchantCategory = MerchantCategory.newBuilder().setDescriptorId(id)
                .setSource(CategorySource.CATEGORY_SOURCE_MCC).setMerchantLabel(label)
                .setMerchantLabelSource(label == MerchantLabel.MERCHANT_LABEL_UNKNOWN
                        ? CategorySource.CATEGORY_SOURCE_UNKNOWN : CategorySource.CATEGORY_SOURCE_MCC)
                .build();
        return new Transaction(id, "salary", null, 100, "DKK", direction, LocalDate.of(2026, 10, 1), null, null,
                null, List.of(description), null, merchantCategory);
    }
}
