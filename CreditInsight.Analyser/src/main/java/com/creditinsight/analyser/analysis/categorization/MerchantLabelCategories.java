package com.creditinsight.analyser.analysis.categorization;

import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.counterparties.v1.MerchantLabel;
import java.util.Optional;

/**
 * Maps the Counterparties service's merchant label (from the Visa MCC lookup or AI) to a category.
 * A label says what kind of business the merchant is, so it decides debits; of credits only gambling payouts are
 * categorized, because a credit from any other merchant may be a refund or something else. An unknown or missing
 * label gives no category, and the caller falls back to its own patterns.
 */
final class MerchantLabelCategories {
    private MerchantLabelCategories() {}

    static Optional<Category> categoryOf(Transaction transaction) {
        if (transaction.merchantCategory() == null) {
            return Optional.empty();
        }
        MerchantLabel label = transaction.merchantCategory().getMerchantLabel();
        if (transaction.direction() == TransactionDirection.CREDIT) {
            return label == MerchantLabel.MERCHANT_LABEL_GAMBLING_OPERATOR
                    ? Optional.of(Category.GAMBLING_WINNINGS) : Optional.empty();
        }
        return Optional.ofNullable(switch (label) {
            case MERCHANT_LABEL_GROCERY_RETAILER -> Category.GROCERIES;
            case MERCHANT_LABEL_GENERAL_RETAILER -> Category.SHOPPING;
            case MERCHANT_LABEL_INSURANCE_PROVIDER -> Category.INSURANCE;
            case MERCHANT_LABEL_FOOD_SERVICE -> Category.RESTAURANTS_AND_TAKEAWAY;
            case MERCHANT_LABEL_MOTOR_FUEL_RETAILER, MERCHANT_LABEL_EV_CHARGING_PROVIDER -> Category.TRANSPORT_VARIABLE;
            case MERCHANT_LABEL_GAMBLING_OPERATOR -> Category.GAMBLING;
            case MERCHANT_LABEL_DEBT_COLLECTION_AGENCY -> Category.DEBT_COLLECTION;
            case MERCHANT_LABEL_AIR_CARRIER, MERCHANT_LABEL_LODGING_PROVIDER, MERCHANT_LABEL_AUTO_RENTAL_PROVIDER,
                 MERCHANT_LABEL_DRINKING_PLACE ->
                    Category.LEISURE_AND_TRAVEL;
            case MERCHANT_LABEL_UTILITY_PROVIDER -> Category.UTILITIES;
            case MERCHANT_LABEL_CASH_DISBURSEMENT -> Category.CASH_WITHDRAWAL;
            default -> null;
        });
    }
}
