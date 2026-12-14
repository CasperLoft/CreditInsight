package com.creditinsight.counterparties;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.counterparties.v1.MerchantLabel;
import com.creditinsight.counterparties.v1.VisaMccMatch;
import com.fasterxml.jackson.databind.ObjectMapper;
import java.io.IOException;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.CsvSource;
import org.junit.jupiter.params.provider.NullAndEmptySource;
import org.junit.jupiter.params.provider.ValueSource;
import org.springframework.core.io.ClassPathResource;

class MccCategoryLookupTest {
    private static final String EDITION = "October 2026";
    private static final MccCategoryLookup LOOKUP = new MccCategoryLookup();

    @ParameterizedTest
    @CsvSource(delimiter = '|', value = {
            "0742 | Veterinary Services | 27",
            "3000 | UNITED AIRLINES | 30",
            "3351 | AFFILIATED AUTO RENTAL | 35",
            "5411 | Grocery Stores and Supermarkets | 63",
            "6012 | Financial Institutions – Merchandise, Services, and Debt Repayment | 83",
            "7995 | Betting, including Lottery Tickets, Casino Gaming Chips, Off-Track Betting, Wagers at Race Tracks and games of chance to win prizes of monetary value | 98"
    })
    void returnsTheExactVisaEntry(String code, String title, int pdfPage) {
        assertThat(LOOKUP.find(code).map(MccCategoryLookup.Match::visaMatch)).contains(VisaMccMatch.newBuilder()
                .setCode(code)
                .setTitle(title)
                .setPdfPage(pdfPage)
                .setCatalogueEdition(EDITION)
                .build());
    }

    @ParameterizedTest
    @CsvSource({
            "3000, MERCHANT_LABEL_AIR_CARRIER",
            "3351, MERCHANT_LABEL_AUTO_RENTAL_PROVIDER",
            "3501, MERCHANT_LABEL_LODGING_PROVIDER",
            "4111, MERCHANT_LABEL_PASSENGER_TRANSPORT",
            "4814, MERCHANT_LABEL_TELECOMMUNICATIONS_PROVIDER",
            "4899, MERCHANT_LABEL_DIGITAL_MEDIA",
            "4900, MERCHANT_LABEL_UTILITY_PROVIDER",
            "5311, MERCHANT_LABEL_GENERAL_RETAILER",
            "5815, MERCHANT_LABEL_DIGITAL_MEDIA",
            "6300, MERCHANT_LABEL_INSURANCE_PROVIDER",
            "7997, MERCHANT_LABEL_FITNESS_RECREATION",
            "5411, MERCHANT_LABEL_GROCERY_RETAILER",
            "5541, MERCHANT_LABEL_MOTOR_FUEL_RETAILER",
            "5552, MERCHANT_LABEL_EV_CHARGING_PROVIDER",
            "5812, MERCHANT_LABEL_FOOD_SERVICE",
            "5813, MERCHANT_LABEL_DRINKING_PLACE",
            "6010, MERCHANT_LABEL_CASH_DISBURSEMENT",
            "6011, MERCHANT_LABEL_CASH_DISBURSEMENT",
            "6012, MERCHANT_LABEL_UNKNOWN",
            "7033, MERCHANT_LABEL_LODGING_PROVIDER",
            "7322, MERCHANT_LABEL_DEBT_COLLECTION_AGENCY",
            "7995, MERCHANT_LABEL_GAMBLING_OPERATOR"
    })
    void assignsAReviewedMerchantLabelWhenTheVisaEntrySupportsIt(String code, MerchantLabel label) {
        assertThat(LOOKUP.find(code).map(MccCategoryLookup.Match::merchantLabel)).contains(label);
    }

    @ParameterizedTest
    @NullAndEmptySource
    @ValueSource(strings = {" ", " 5411", "5411 ", "54A1", "541", "005411", "５４１１", "0000", "3309"})
    void leavesMissingMalformedAndUnlistedCodesUnmatched(String code) {
        assertThat(LOOKUP.find(code)).isEmpty();
    }

    @Test
    void indexesTheCompletePinnedCatalogue() throws IOException {
        try (var input = new ClassPathResource("visa-mcc-catalog.json").getInputStream()) {
            var catalogue = new ObjectMapper().readTree(input);
            assertThat(catalogue.path("source").path("edition").asText()).isEqualTo(EDITION);

            var entries = catalogue.path("entries");
            assertThat(entries.size()).isEqualTo(938);
            for (var entry : entries) {
                var code = entry.path("code").asText();
                assertThat(LOOKUP.find(code).map(MccCategoryLookup.Match::visaMatch))
                        .contains(VisaMccMatch.newBuilder()
                                .setCode(code)
                                .setTitle(entry.path("title").asText())
                                .setPdfPage(entry.path("pdfPage").asInt())
                                .setCatalogueEdition(EDITION)
                                .build());
            }
        }
    }
}
