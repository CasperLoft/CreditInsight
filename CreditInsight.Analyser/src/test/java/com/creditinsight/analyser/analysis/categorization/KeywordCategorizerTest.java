package com.creditinsight.analyser.analysis.categorization;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.counterparties.v1.CategorySource;
import com.creditinsight.counterparties.v1.MerchantCategory;
import com.creditinsight.counterparties.v1.MerchantLabel;
import java.time.LocalDate;
import java.util.List;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.CsvSource;

class KeywordCategorizerTest {
    private final KeywordCategorizer categorizer = new KeywordCategorizer();

    @ParameterizedTest(name = "{0} {1} / {2} -> {3}")
    @CsvSource(delimiter = '|', textBlock = """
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
            DEBIT  | Andel Energi               | BS ANDEL ENERGI                         | UTILITIES
            DEBIT  | Ukendt                     | BS FORENINGSKONTINGENT                  | UNKNOWN
            DEBIT  | Elgiganten                 | ELGIGANTEN                              | UNKNOWN
            DEBIT  | Netto                      | KØB HUSLEJE-BOG                         | UNKNOWN
            DEBIT  | Midttrafik                 | MIDTTRAFIK PENDLERKORT                  | TRANSPORT_FIXED
            CREDIT | Norlys                     | BS NORLYS EL                            | UNKNOWN
            DEBIT  | Danske Bank                | RENTER OVERTRÆK                         | PENALTY_FEES
            DEBIT  | Danske Bank                | OVERTRÆKSGEBYR                          | PENALTY_FEES
            DEBIT  | Norlys                     | BS RYKKERGEBYR NORLYS EL                | PENALTY_FEES
            DEBIT  | Telenor                    | RYKKER 2 FAKTURA 4471                   | PENALTY_FEES
            DEBIT  | Lindorff                   | MORARENTER FAKTURA 4471                 | PENALTY_FEES
            DEBIT  | Danske Bank                | RETURGEBYR BETALINGSSERVICE             | PENALTY_FEES
            DEBIT  | Telia                      | GEBYR FOR SEN BETALING                  | PENALTY_FEES
            DEBIT  | Danske Bank                | KORTGEBYR                               | UNKNOWN
            DEBIT  | Danske Bank                | RENTER                                  | UNKNOWN
            DEBIT  | Ilva                       | SOFAOVERTRÆK                            | UNKNOWN
            CREDIT | Norlys                     | TILBAGEBETALT RYKKERGEBYR               | UNKNOWN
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
        var rent = new Transaction("rent", "salary", null, 50_000, "DKK", TransactionDirection.DEBIT,
                LocalDate.of(2026, 10, 1), null, null, "Østbo Boligforening", List.of("BS HUSLEJE ØSTBO BOLIGFORENING"));
        var in = dated("in", "savings", TransactionDirection.CREDIT, 50_000, 0);

        assertThat(categorizer.categorize(List.of(rent, in))).extracting(r -> r.category())
                .containsExactly(Category.HOUSING_RENT, Category.UNKNOWN);
    }

    @Test
    void neverPairsTransactionsThatAreNotDescribedAsTransfers() {
        // A purchase by bank transfer and an unrelated payment in: same amount, two accounts, one day apart.
        var paid = new Transaction("paid", "savings", null, 50_000, "DKK", TransactionDirection.DEBIT,
                LocalDate.of(2026, 10, 1), null, null, "Webshop", List.of("Faktura 1043"), null, null);
        var received = new Transaction("received", "salary", null, 50_000, "DKK", TransactionDirection.CREDIT,
                LocalDate.of(2026, 10, 2), null, null, "Jens Hansen", List.of("Tak for lån"), null, null);
        var halfDescribed = dated("half", "salary", TransactionDirection.CREDIT, 50_000, 0);

        assertThat(categorizer.categorize(List.of(paid, received))).extracting(r -> r.category())
                .containsExactly(Category.UNKNOWN, Category.UNKNOWN);
        assertThat(categorizer.categorize(List.of(paid, halfDescribed))).extracting(r -> r.category())
                .containsExactly(Category.UNKNOWN, Category.UNKNOWN);
    }

    @Test
    void pairsTheBanksOwnTransferWording() {
        var out = new Transaction("out", "savings", null, 50_000, "DKK", TransactionDirection.DEBIT,
                LocalDate.of(2026, 10, 1), null, null, null, List.of("Overført til Lønkonto"), null, null);
        var in = new Transaction("in", "salary", null, 50_000, "DKK", TransactionDirection.CREDIT,
                LocalDate.of(2026, 10, 1), null, null, null, List.of("Fra egen konto"), null, null);

        assertThat(categorizer.categorize(List.of(out, in))).extracting(r -> r.category())
                .containsExactly(Category.TRANSFER_OWN_ACCOUNT, Category.TRANSFER_OWN_ACCOUNT);
    }

    @Test
    void neverPairsACardPaymentAsATransfer() {
        // An unlabelled MCC leaves the purchase UNKNOWN, but a card payment is never an own-account transfer.
        var purchase = new Transaction("buy", "savings", null, 50_000, "DKK", TransactionDirection.DEBIT,
                LocalDate.of(2026, 10, 1), null, null, "Elgiganten", List.of("ELGIGANTEN"), "5732", null);
        var in = dated("in", "salary", TransactionDirection.CREDIT, 50_000, 2);

        assertThat(categorizer.categorize(List.of(purchase, in))).extracting(r -> r.category())
                .containsExactly(Category.UNKNOWN, Category.UNKNOWN);
    }

    private static Transaction dated(String id, String account, TransactionDirection direction, long amountMinor,
                                     int day) {
        return new Transaction(id, account, null, amountMinor, "DKK", direction, LocalDate.of(2026, 10, 1).plusDays(day),
                null, null, null, List.of("Overførsel"));
    }

    @ParameterizedTest(name = "{0} {1} -> {2}")
    @CsvSource(delimiter = '|', textBlock = """
            DEBIT  | MERCHANT_LABEL_GENERAL_RETAILER        | SHOPPING
            CREDIT | MERCHANT_LABEL_GENERAL_RETAILER        | UNKNOWN
            DEBIT  | MERCHANT_LABEL_INSURANCE_PROVIDER      | INSURANCE
            CREDIT | MERCHANT_LABEL_INSURANCE_PROVIDER      | UNKNOWN
            DEBIT  | MERCHANT_LABEL_PASSENGER_TRANSPORT     | UNKNOWN
            DEBIT  | MERCHANT_LABEL_FITNESS_RECREATION      | UNKNOWN
            DEBIT  | MERCHANT_LABEL_DIGITAL_MEDIA           | UNKNOWN
            DEBIT  | MERCHANT_LABEL_TELECOMMUNICATIONS_PROVIDER | UNKNOWN
            DEBIT  | MERCHANT_LABEL_MEMBERSHIP_SERVICES     | UNKNOWN
            DEBIT  | MERCHANT_LABEL_GROCERY_RETAILER        | GROCERIES
            DEBIT  | MERCHANT_LABEL_FOOD_SERVICE            | RESTAURANTS_AND_TAKEAWAY
            DEBIT  | MERCHANT_LABEL_DRINKING_PLACE          | LEISURE_AND_TRAVEL
            CREDIT | MERCHANT_LABEL_DRINKING_PLACE          | UNKNOWN
            DEBIT  | MERCHANT_LABEL_MOTOR_FUEL_RETAILER     | TRANSPORT_VARIABLE
            DEBIT  | MERCHANT_LABEL_EV_CHARGING_PROVIDER    | TRANSPORT_VARIABLE
            DEBIT  | MERCHANT_LABEL_GAMBLING_OPERATOR       | GAMBLING
            CREDIT | MERCHANT_LABEL_GAMBLING_OPERATOR       | GAMBLING_WINNINGS
            DEBIT  | MERCHANT_LABEL_DEBT_COLLECTION_AGENCY  | DEBT_COLLECTION
            DEBIT  | MERCHANT_LABEL_AIR_CARRIER             | LEISURE_AND_TRAVEL
            DEBIT  | MERCHANT_LABEL_LODGING_PROVIDER        | LEISURE_AND_TRAVEL
            DEBIT  | MERCHANT_LABEL_AUTO_RENTAL_PROVIDER    | LEISURE_AND_TRAVEL
            DEBIT  | MERCHANT_LABEL_UTILITY_PROVIDER        | UTILITIES
            DEBIT  | MERCHANT_LABEL_CASH_DISBURSEMENT       | CASH_WITHDRAWAL
            CREDIT | MERCHANT_LABEL_CASH_DISBURSEMENT       | UNKNOWN
            CREDIT | MERCHANT_LABEL_GROCERY_RETAILER        | UNKNOWN
            CREDIT | MERCHANT_LABEL_DEBT_COLLECTION_AGENCY  | UNKNOWN
            DEBIT  | MERCHANT_LABEL_UNKNOWN                 | UNKNOWN
            """)
    void categorizesFromTheMerchantLabel(TransactionDirection direction, MerchantLabel label, Category expected) {
        assertThat(categorizer.categorize(List.of(labelled("tx-1", direction, label, "SYNTHETIC MERCHANT"))))
                .singleElement().satisfies(result -> assertThat(result.category()).isEqualTo(expected));
    }

    @Test
    void neverTreatsACardPurchaseAsAPenaltyFee() {
        var purchase = new Transaction("buy", "account-a", null, 49_900, "DKK", TransactionDirection.DEBIT,
                null, null, null, "Bolia", List.of("OVERTRÆK TIL SOFA"), "5712", null);

        assertThat(categorizer.categorize(List.of(purchase))).singleElement()
                .satisfies(result -> assertThat(result.category()).isEqualTo(Category.UNKNOWN));
    }

    @Test
    void recognizesNoMerchantByName() {
        var stake = new Transaction("stake", "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, "LeoVegas Gaming plc", List.of("LEOVEGAS.DK MALTA"));
        var inkasso = new Transaction("inkasso", "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, "Lowell Danmark A/S", List.of("BS LOWELL AFDRAG"));

        assertThat(categorizer.categorize(List.of(stake, inkasso))).extracting(r -> r.category())
                .containsExactly(Category.UNKNOWN, Category.UNKNOWN);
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
