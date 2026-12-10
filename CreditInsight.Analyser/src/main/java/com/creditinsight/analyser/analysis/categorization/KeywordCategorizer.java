package com.creditinsight.analyser.analysis.categorization;

import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import java.util.regex.Pattern;

/**
 * Prototype categorizer that matches a few deterministic patterns in the counterparty and description, so the rules
 * can be exercised end to end until the real categorization source is integrated (CRED-34, CRED-36). Everything it
 * does not recognize is {@code UNKNOWN}; it never guesses.
 *
 * <ul>
 *   <li>Gambling operators licensed in Denmark, by brand or company name: debits are {@code GAMBLING}, credits
 *       {@code GAMBLING_WINNINGS}. A payment processor such as Trustly only matches when the text names an operator.</li>
 *   <li>Debits to inkasso agencies and Gældsstyrelsen are {@code DEBT_COLLECTION}.</li>
 *   <li>Credits whose description has the word {@code LØN} are {@code INCOME_SALARY}; Børne- og ungeydelse is
 *       {@code INCOME_PUBLIC_BENEFIT}.</li>
 * </ul>
 */
public final class KeywordCategorizer implements TransactionCategorizer {
    // Word boundaries keep short brand names from matching inside other words.
    private static final Pattern GAMBLING_OPERATOR = words(
            "leovegas", "bet365", "hillside\\W+\\(?sports", "unibet", "trannel\\W+international", "danske\\W*spil",
            "mr\\W*green", "nordicbet", "betsson", "betano", "comeon", "casumo", "pokerstars", "bwin",
            "maria\\W*casino", "spilnu", "888\\W*(casino|sport|poker)", "expekt");
    private static final Pattern DEBT_COLLECTOR = words("inkasso", "gældsstyrelsen", "lowell", "intrum");
    private static final Pattern SALARY = words("løn");
    private static final Pattern CHILD_BENEFIT = words("børne-?\\s*og\\s+ungeydelse");

    @Override
    public List<CategorizedTransaction> categorize(List<Transaction> transactions) {
        return transactions.stream().map(t -> new CategorizedTransaction(t, categoryOf(t))).toList();
    }

    private static Category categoryOf(Transaction transaction) {
        String text = (transaction.counterparty() == null ? "" : transaction.counterparty()) + "\n"
                + String.join("\n", transaction.remittanceInformation());
        String description = String.join("\n", transaction.remittanceInformation());
        boolean credit = transaction.direction() == TransactionDirection.CREDIT;
        if (GAMBLING_OPERATOR.matcher(text).find()) {
            return credit ? Category.GAMBLING_WINNINGS : Category.GAMBLING;
        }
        if (!credit && DEBT_COLLECTOR.matcher(text).find()) {
            return Category.DEBT_COLLECTION;
        }
        if (credit && SALARY.matcher(description).find()) {
            return Category.INCOME_SALARY;
        }
        if (credit && CHILD_BENEFIT.matcher(description).find()) {
            return Category.INCOME_PUBLIC_BENEFIT;
        }
        return Category.UNKNOWN;
    }

    private static Pattern words(String... alternatives) {
        return Pattern.compile("(?<![\\p{L}\\p{N}])(" + String.join("|", alternatives) + ")(?![\\p{L}\\p{N}])",
                Pattern.CASE_INSENSITIVE | Pattern.UNICODE_CASE);
    }
}
