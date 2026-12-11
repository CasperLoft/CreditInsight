package com.creditinsight.analyser.analysis.categorization;

import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.regex.Pattern;

/**
 * Deterministic categorizer. A transaction with a known merchant label from the Counterparties service gets the label's category
 * ({@link MerchantLabelCategories}); the rest are matched against a few patterns in the description. Recognizing
 * merchants by name belongs to the Counterparties service, so no pattern here names a merchant. Everything it does not recognize
 * is {@code UNKNOWN}; it never guesses.
 *
 * <ul>
 *   <li>Credits whose description has the word {@code LØN} are {@code INCOME_SALARY}; credits described as Børne- og
 *       ungeydelse are {@code INCOME_PUBLIC_BENEFIT}. Both name the kind of payment, not who paid it.</li>
 *   <li>Betalingsservice debits (description starting {@code BS}) for rent, childcare, insurance and a-kasse, and
 *       utilities are {@code HOUSING_RENT}, {@code CHILDCARE}, {@code INSURANCE} and {@code UTILITIES}. A-kasse counts
 *       as insurance, so no category reveals union membership. Commuter passes are {@code TRANSPORT_FIXED}.</li>
 *   <li>Debits without an MCC that name a penalty fee are {@code PENALTY_FEES}: a reminder fee (rykker…), overdraft
 *       interest or fees (overtræk…), late-payment interest (morarente…), a returned-payment fee or a fee for late
 *       payment. Banks and creditors book these fees themselves, never as a card payment, so a debit with an MCC is a
 *       purchase and never matches. Plain "gebyr" or "renter" is not enough: card fees and loan interest are not
 *       penalties.</li>
 *   <li>A debit and a credit left {@code UNKNOWN}, both without an MCC and both described as a transfer (overført…,
 *       overførsel…, egen konto), of equal amount and currency, on two different accounts of the applicant and at most
 *       {@value #TRANSFER_WINDOW_DAYS} days apart, are both {@code TRANSFER_OWN_ACCOUNT}. A pair with weaker evidence
 *       stays {@code UNKNOWN}: the debit then counts as spending, never hidden as a transfer.</li>
 * </ul>
 */
public final class KeywordCategorizer implements TransactionCategorizer {
    // Word boundaries keep short words from matching inside other words.
    private static final Pattern SALARY = words("løn");
    private static final Pattern CHILD_BENEFIT = words("børne-?\\s*og\\s+ungeydelse");
    private static final Pattern BETALINGSSERVICE = Pattern.compile("^\\s*BS\\s", Pattern.CASE_INSENSITIVE);
    private static final Pattern RENT = words("husleje");
    private static final Pattern CHILDCARE = words("sfo", "daginstitution", "vuggestue", "børnehave", "dagpleje");
    private static final Pattern INSURANCE = words("\\p{L}*forsikring", "a-kasse");
    private static final Pattern UTILITIES = words("el", "energi", "varme", "vand", "internet", "bredbånd", "mobil");
    private static final Pattern COMMUTER_PASS = words("pendlerkort", "periodekort");
    private static final Pattern PENALTY_FEE = words("rykker\\p{L}*", "overtræk\\p{L}*", "morarente\\p{L}*",
            "returgebyr", "afvisningsgebyr", "for\\s+sen\\s+betaling");
    private static final Pattern TRANSFER = words("overf(?:ø|o|oe)r\\p{L}*", "egen\\s+konto", "egne\\s+konti");
    static final int TRANSFER_WINDOW_DAYS = 3;

    @Override
    public List<CategorizedTransaction> categorize(List<Transaction> transactions) {
        Category[] categories = transactions.stream().map(KeywordCategorizer::categoryOf).toArray(Category[]::new);
        pairOwnAccountTransfers(transactions, categories);
        List<CategorizedTransaction> result = new ArrayList<>(transactions.size());
        for (int i = 0; i < transactions.size(); i++) {
            result.add(new CategorizedTransaction(transactions.get(i), categories[i]));
        }
        return List.copyOf(result);
    }

    // Pairs each UNKNOWN debit, earliest first, with the nearest-dated unpaired UNKNOWN credit that mirrors it. Only
    // transactions described as a transfer qualify; one with an MCC is a card payment or refund, never a transfer.
    private static void pairOwnAccountTransfers(List<Transaction> transactions, Category[] categories) {
        List<Integer> debits = new ArrayList<>();
        List<Integer> credits = new ArrayList<>();
        for (int i = 0; i < transactions.size(); i++) {
            if (categories[i] == Category.UNKNOWN && transactions.get(i).date() != null
                    && hasNoMcc(transactions.get(i)) && describedAsTransfer(transactions.get(i))) {
                (transactions.get(i).direction() == TransactionDirection.DEBIT ? debits : credits).add(i);
            }
        }
        debits.sort(Comparator.comparing(i -> transactions.get(i).date()));
        for (int d : debits) {
            Transaction debit = transactions.get(d);
            credits.stream()
                    .filter(c -> categories[c] == Category.UNKNOWN && mirrors(debit, transactions.get(c)))
                    .min(Comparator.comparingLong(c -> gapDays(debit, transactions.get(c))))
                    .ifPresent(c -> {
                        categories[d] = Category.TRANSFER_OWN_ACCOUNT;
                        categories[c] = Category.TRANSFER_OWN_ACCOUNT;
                    });
        }
    }

    private static boolean mirrors(Transaction debit, Transaction credit) {
        return debit.amountMinor() == credit.amountMinor()
                && debit.currency().equals(credit.currency())
                && !debit.accountId().equals(credit.accountId())
                && gapDays(debit, credit) <= TRANSFER_WINDOW_DAYS;
    }

    private static long gapDays(Transaction a, Transaction b) {
        return Math.abs(ChronoUnit.DAYS.between(a.date(), b.date()));
    }

    private static Category categoryOf(Transaction transaction) {
        return MerchantLabelCategories.categoryOf(transaction).orElseGet(() -> keywordCategoryOf(transaction));
    }

    private static Category keywordCategoryOf(Transaction transaction) {
        String description = String.join("\n", transaction.remittanceInformation());
        boolean credit = transaction.direction() == TransactionDirection.CREDIT;
        if (credit && SALARY.matcher(description).find()) {
            return Category.INCOME_SALARY;
        }
        if (credit && CHILD_BENEFIT.matcher(description).find()) {
            return Category.INCOME_PUBLIC_BENEFIT;
        }
        // Before Betalingsservice: "BS RYKKERGEBYR NORLYS EL" is a penalty, not a utility bill.
        if (!credit && hasNoMcc(transaction) && PENALTY_FEE.matcher(description).find()) {
            return Category.PENALTY_FEES;
        }
        if (!credit && BETALINGSSERVICE.matcher(description).find()) {
            if (RENT.matcher(description).find()) {
                return Category.HOUSING_RENT;
            }
            if (CHILDCARE.matcher(description).find()) {
                return Category.CHILDCARE;
            }
            if (INSURANCE.matcher(description).find()) {
                return Category.INSURANCE;
            }
            if (UTILITIES.matcher(description).find()) {
                return Category.UTILITIES;
            }
        }
        if (!credit && COMMUTER_PASS.matcher(description).find()) {
            return Category.TRANSPORT_FIXED;
        }
        return Category.UNKNOWN;
    }

    private static boolean describedAsTransfer(Transaction transaction) {
        return TRANSFER.matcher(String.join("\n", transaction.remittanceInformation())).find();
    }

    private static boolean hasNoMcc(Transaction transaction) {
        return transaction.merchantCategoryCode() == null || transaction.merchantCategoryCode().isBlank();
    }

    private static Pattern words(String... alternatives) {
        return Pattern.compile("(?<![\\p{L}\\p{N}])(" + String.join("|", alternatives) + ")(?![\\p{L}\\p{N}])",
                Pattern.CASE_INSENSITIVE | Pattern.UNICODE_CASE);
    }
}
