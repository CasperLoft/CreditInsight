package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CurrencyBudget;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisResult;
import com.creditinsight.analysis.v1.AnalysisStatus;
import com.creditinsight.analysis.v1.AnalysisSummary;
import com.creditinsight.analysis.v1.CategorizationStatus;
import com.creditinsight.analysis.v1.CurrencyTotal;
import com.creditinsight.analysis.v1.TransactionCategoryComparison;
import com.creditinsight.analysis.v1.TransactionCategorySource;
import java.time.DateTimeException;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Optional;
import java.util.function.Function;
import java.util.stream.Collectors;
import org.springframework.stereotype.Component;

/** Maps the shared contract to the transport-independent analysis coordinator. */
@Component
class GrpcTransactionAnalyser implements TransactionAnalyser {
    static final String CATEGORIZATION_INCOMPLETE = "CATEGORIZATION_INCOMPLETE";
    private final AnalysisCoordinator coordinator;
    private final CounterpartiesClient counterparties;

    GrpcTransactionAnalyser(AnalysisCoordinator coordinator, CounterpartiesClient counterparties) { this.coordinator = coordinator; this.counterparties = counterparties; }

    @Override
    public AnalysisResult analyse(AnalysisRequest request) {
        List<Transaction> transactions = request.getTransactionsList().stream().map(GrpcTransactionAnalyser::toModel).toList();
        var categorization = counterparties.categorize(transactions, request.getAiFallbackEnabled());
        transactions = transactions.stream().map(t -> t.withMerchantCategory(categorization.categories().get(t.transactionId()))).toList();
        var result = coordinator.analyse(request.getAnalysisId(), transactions);
        var summary = AnalysisSummary.newBuilder().setTransactionCount(result.transactionCount());
        Map<String, CurrencyBudget> budgets = result.budgets().stream()
                .collect(Collectors.toMap(CurrencyBudget::currency, Function.identity()));
        for (var total : result.currencyTotals()) {
            var contract = CurrencyTotal.newBuilder().setCurrency(total.currency())
                    .setTotalInMinor(total.totalInMinor()).setTotalOutMinor(total.totalOutMinor())
                    .setDiscretionaryMinor(total.discretionaryMinor());
            CurrencyBudget budget = budgets.get(total.currency());
            if (budget != null) {
                contract.setIncomeMinor(budget.incomeMinor()).setFixedCostsMinor(budget.fixedMinor())
                        .setVariableSpendingMinor(budget.variableMinor())
                        .setDisposableMinor(budget.disposableMinor()).setRemainingMinor(budget.remainingMinor());
            }
            summary.addCurrencyTotals(contract);
        }
        if (result.period() != null) {
            // LocalDate.toString() is ISO 8601 (yyyy-MM-dd), the format the contract uses.
            summary.setPeriodStart(result.period().start().toString())
                    .setPeriodEnd(result.period().end().toString());
        }
        var response = AnalysisResult.newBuilder().setAnalysisId(result.analysisId())
                .setStatus(AnalysisStatus.ANALYSIS_STATUS_COMPLETED)
                .setSummary(summary)
                .setCategorizationStatus(categorization.status())
                .addAllClaudeCalls(categorization.claudeCalls())
                .addAllMerchantCategories(transactions.stream().map(Transaction::merchantCategory).toList());
        for (var categorized : result.categorizedTransactions()) {
            var comparison = TransactionCategoryComparison.newBuilder()
                    .setTransactionId(categorized.transactionId()).setCategoryUsed(categorized.category().name())
                    .setCategorySource(switch (categorized.source()) {
                        case RULE -> TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_RULE;
                        case MCC -> TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_MCC;
                        case AI -> TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_AI;
                        case UNKNOWN -> TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_UNKNOWN;
                    });
            var merchant = categorized.transaction().merchantCategory();
            if (merchant.hasAiTransactionSuggestion()) comparison.setAiSuggestion(merchant.getAiTransactionSuggestion());
            response.addTransactionCategories(comparison);
        }
        var flags = new ArrayList<>(result.flags());
        categorizationIncomplete(categorization.status()).ifPresent(flags::add);
        for (var flag : flags) {
            response.addFlags(com.creditinsight.analysis.v1.AnalysisFlag.newBuilder()
                    .setRuleId(flag.code()).setExplanation(flag.explanation()).setReason(flag.reason())
                    .setSeverity(toContract(flag.severity()))
                    .addAllTransactionIds(flag.transactionIds()));
        }
        return response.build();
    }

    /**
     * Without complete merchant labels, the flags that depend on them (gambling, debt collection, cash withdrawals) can
     * miss transactions, so the findings say so instead of only the categorization status.
     */
    static Optional<AnalysisFlag> categorizationIncomplete(CategorizationStatus status) {
        if (status == CategorizationStatus.CATEGORIZATION_STATUS_COMPLETE) {
            return Optional.empty();
        }
        String cause = status == CategorizationStatus.CATEGORIZATION_STATUS_INCOMPLETE
                ? "returned an incomplete result" : "was unavailable or returned no status";
        return Optional.of(new AnalysisFlag(CATEGORIZATION_INCOMPLETE,
                "Some transactions could not be given a merchant category.\n"
                        + "Gambling, debt collection and cash withdrawals may be missing from the other flags.\n"
                        + "Fixed costs such as utilities may be counted as other spending.\n"
                        + "Check the transactions manually.",
                "The merchant categorization service %s.".formatted(cause),
                FlagSeverity.MEDIUM, List.of()));
    }

    /** Rejects a transaction the contract does not allow, so rules never see half-valid data. */
    private static Transaction toModel(com.creditinsight.analysis.v1.Transaction transaction) {
        requireText(transaction.getTransactionId(), "transaction_id");
        requireText(transaction.getAccountId(), "account_id");
        requireText(transaction.getCurrency(), "currency");
        if (transaction.getAmountMinor() < 0) {
            throw new IllegalArgumentException("amount_minor must not be negative");
        }
        return new Transaction(
                transaction.getTransactionId(), transaction.getAccountId(),
                transaction.hasEntryReference() ? transaction.getEntryReference() : null,
                // One spelling per currency, as in CurrencyTotals, so budgets and rules group "dkk" with "DKK".
                transaction.getAmountMinor(), transaction.getCurrency().toUpperCase(Locale.ROOT),
                toModel(transaction.getDirection()),
                transaction.hasBookingDate() ? parseDate(transaction.getBookingDate(), "booking_date") : null,
                transaction.hasTransactionDate() ? parseDate(transaction.getTransactionDate(), "transaction_date") : null,
                transaction.hasValueDate() ? parseDate(transaction.getValueDate(), "value_date") : null,
                transaction.hasCounterparty() ? transaction.getCounterparty() : null,
                transaction.getRemittanceInformationList(),
                transaction.hasMerchantCategoryCode() ? transaction.getMerchantCategoryCode() : null, null);
    }

    private static TransactionDirection toModel(com.creditinsight.analysis.v1.TransactionDirection direction) {
        return switch (direction) {
            case TRANSACTION_DIRECTION_CREDIT -> TransactionDirection.CREDIT;
            case TRANSACTION_DIRECTION_DEBIT -> TransactionDirection.DEBIT;
            default -> throw new IllegalArgumentException("direction must be credit or debit");
        };
    }

    private static com.creditinsight.analysis.v1.FlagSeverity toContract(FlagSeverity severity) {
        return switch (severity) {
            case LOW -> com.creditinsight.analysis.v1.FlagSeverity.FLAG_SEVERITY_LOW;
            case MEDIUM -> com.creditinsight.analysis.v1.FlagSeverity.FLAG_SEVERITY_MEDIUM;
            case HIGH -> com.creditinsight.analysis.v1.FlagSeverity.FLAG_SEVERITY_HIGH;
        };
    }

    private static void requireText(String value, String field) {
        if (value.isBlank()) {
            throw new IllegalArgumentException(field + " is required");
        }
    }

    // The message names the field only: the value could be personal data.
    private static LocalDate parseDate(String value, String field) {
        try {
            return LocalDate.parse(value);
        } catch (DateTimeException e) {
            throw new IllegalArgumentException(field + " must be a valid date");
        }
    }
}
