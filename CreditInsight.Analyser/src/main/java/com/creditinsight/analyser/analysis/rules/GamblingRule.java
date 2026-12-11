package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.AnalysisPeriods;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.AnalysisPeriod;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.math.BigDecimal;
import java.math.MathContext;
import java.time.LocalDate;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Objects;
import java.util.TreeSet;
import java.util.function.Function;
import java.util.stream.Collectors;

/**
 * Raises one {@code GAMBLING} flag when any transaction is categorized {@code GAMBLING}, and lists every
 * {@code GAMBLING} and {@code GAMBLING_WINNINGS} transaction. Winnings never count as income; they only reduce the net
 * loss. The flag describes spending; it does not assess gambling addiction.
 *
 * <p>Amounts are compared per currency, never across currencies. Severity, from {@link GamblingThresholds}:
 * <ul>
 *   <li>High: share of income at or above {@code shareHighPct}, at least {@code repeatDaysHigh} days with
 *       {@code repeatDepositCount} or more deposits, or a trend of {@code trendHigh} or more once already medium.</li>
 *   <li>Medium: share of income at or above {@code shareMediumPct}, or {@code daysPerMonthMedium} gambling days per
 *       month or more (a period shorter than a month counts as one month).</li>
 *   <li>Low: any other gambling.</li>
 * </ul>
 * Income is the sum of credits in an income category. Without any, the share is not available and the other criteria
 * decide. When income may be incomplete ({@link BudgetThresholds#unrecognizedCreditPct()}), the share is reported
 * against recognized income but does not raise the severity. Days, monthly averages and the trend use dated transactions only.
 */
public final class GamblingRule implements AnalysisRule {
    static final String CODE = "GAMBLING";
    private static final BigDecimal DAYS_PER_MONTH = new BigDecimal("30.4375");

    private final GamblingThresholds thresholds;
    private final BudgetThresholds budgetThresholds;

    public GamblingRule(GamblingThresholds thresholds, BudgetThresholds budgetThresholds) {
        this.thresholds = Objects.requireNonNull(thresholds, "thresholds");
        this.budgetThresholds = Objects.requireNonNull(budgetThresholds, "budgetThresholds");
    }

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        List<Transaction> stakes = ofCategory(transactions, Category.GAMBLING);
        if (stakes.isEmpty()) {
            return List.of();
        }
        List<Transaction> winnings = ofCategory(transactions, Category.GAMBLING_WINNINGS);
        AnalysisPeriod period = AnalysisPeriods.covering(
                transactions.stream().map(CategorizedTransaction::transaction).toList()).orElse(null);
        long periodDays = period == null ? 0 : ChronoUnit.DAYS.between(period.start(), period.end()) + 1;

        List<CurrencyFigures> figures = new TreeSet<>(stakes.stream().map(Transaction::currency).toList()).stream()
                .map(currency -> CurrencyFigures.of(currency, transactions, stakes, winnings, period, periodDays,
                        budgetThresholds))
                .toList();
        Map<LocalDate, Long> depositsPerDay = stakes.stream().map(Transaction::date).filter(Objects::nonNull)
                .collect(Collectors.groupingBy(Function.identity(), Collectors.counting()));
        long repeatDays = depositsPerDay.values().stream().filter(n -> n >= thresholds.repeatDepositCount()).count();
        // A period shorter than a month counts as a month, so one bet in a few days is not extrapolated upwards.
        Double daysPerMonth = periodDays == 0 ? null
                : depositsPerDay.size() * DAYS_PER_MONTH.doubleValue()
                        / Math.max(periodDays, DAYS_PER_MONTH.doubleValue());
        long counterparties = stakes.stream().map(Transaction::counterparty).filter(Objects::nonNull)
                .map(c -> c.toLowerCase(Locale.ROOT)).distinct().count();

        List<String> high = new ArrayList<>();
        List<String> medium = new ArrayList<>();
        List<String> notUsed = new ArrayList<>();
        for (CurrencyFigures f : figures) {
            if (f.sharePct() == null) {
                continue;
            }
            if (f.incomeMayBeIncomplete()) {
                notUsed.add(f.currency());
                continue;
            }
            if (f.sharePct() >= thresholds.shareHighPct()) {
                high.add("share of income %s ≥ %s%% (%s)".formatted(pct(f.sharePct()), num(thresholds.shareHighPct()),
                        f.currency()));
            } else if (f.sharePct() >= thresholds.shareMediumPct()) {
                medium.add("share of income %s ≥ %s%% (%s)".formatted(pct(f.sharePct()),
                        num(thresholds.shareMediumPct()), f.currency()));
            }
        }
        if (daysPerMonth != null && daysPerMonth >= thresholds.daysPerMonthMedium()) {
            medium.add("%s gambling days per month ≥ %s".formatted(num(daysPerMonth),
                    num(thresholds.daysPerMonthMedium())));
        }
        if (repeatDays >= thresholds.repeatDaysHigh()) {
            high.add("%d days with %d or more deposits ≥ %d".formatted(repeatDays, thresholds.repeatDepositCount(),
                    thresholds.repeatDaysHigh()));
        }
        if (!high.isEmpty() || !medium.isEmpty()) {
            for (CurrencyFigures f : figures) {
                if (f.trend() != null && f.trend() >= thresholds.trendHigh()) {
                    high.add("trend %s ≥ %s× (%s)".formatted(trend(f.trend()), num(thresholds.trendHigh()),
                            f.currency()));
                }
            }
        }
        FlagSeverity severity = !high.isEmpty() ? FlagSeverity.HIGH
                : !medium.isEmpty() ? FlagSeverity.MEDIUM : FlagSeverity.LOW;

        List<String> ids = transactions.stream()
                .filter(t -> t.category() == Category.GAMBLING || t.category() == Category.GAMBLING_WINNINGS)
                .map(CategorizedTransaction::transactionId).toList();
        return List.of(new AnalysisFlag(CODE,
                explain(figures, counterparties, depositsPerDay.size(), repeatDays, periodDays),
                reason(severity, high, medium, notUsed), severity, ids));
    }

    private String explain(List<CurrencyFigures> figures, long operators, int days, long repeatDays, long periodDays) {
        var text = new StringBuilder("Gambling: ");
        text.append(figures.stream().map(f -> {
            String spend = periodDays == 0
                    ? Amounts.format(f.stakedMinor(), f.currency()) + " staked"
                    : Amounts.formatWhole(BigDecimal.valueOf(f.stakedMinor()).multiply(DAYS_PER_MONTH)
                            .divide(BigDecimal.valueOf(periodDays), MathContext.DECIMAL64), f.currency())
                            + " per month on average";
            String share = f.sharePct() == null ? "no categorized income"
                    : f.incomeMayBeIncomplete() ? pct(f.sharePct()) + " of recognized income; income may be incomplete"
                    : pct(f.sharePct()) + " of income";
            return spend + " (" + share + ")";
        }).collect(Collectors.joining("; ")));
        if (operators > 0) {
            text.append(" with %d counterpart%s".formatted(operators, operators == 1 ? "y" : "ies"));
        }
        if (days > 0) {
            text.append(" on %d day%s".formatted(days, days == 1 ? "" : "s"));
        }
        // Payouts by bank transfer carry no MCC, so most winnings are not identified. Without any, the stakes are not
        // reported as a net loss.
        text.append(". Net over the period: ").append(figures.stream().map(f -> {
            if (f.wonMinor() == 0) {
                return Amounts.formatWhole(BigDecimal.valueOf(f.stakedMinor()), f.currency())
                        + " staked, no winnings identified";
            }
            long net = f.stakedMinor() - f.wonMinor();
            return (net >= 0 ? "loss of " : "win of ") + Amounts.formatWhole(BigDecimal.valueOf(Math.abs(net)),
                    f.currency());
        }).collect(Collectors.joining(", "))).append('.');
        for (CurrencyFigures f : figures) {
            if (f.trend() == null) {
                continue;
            }
            text.append(f.trend().isInfinite()
                    ? " %s spending started after the first third of the period.".formatted(f.currency())
                    : " %s spending changed %s from the first to the last third of the period."
                            .formatted(f.currency(), trend(f.trend())));
        }
        if (repeatDays > 0) {
            text.append(" %d day%s had %d or more deposits.".formatted(repeatDays, repeatDays == 1 ? "" : "s",
                    thresholds.repeatDepositCount()));
        }
        return text.toString();
    }

    private String reason(FlagSeverity severity, List<String> high, List<String> medium, List<String> notUsed) {
        String why = switch (severity) {
            case HIGH -> String.join("; ", high);
            case MEDIUM -> String.join("; ", medium);
            case LOW -> "below the medium thresholds (share of income ≥ %s%%, ≥ %s gambling days per month)"
                    .formatted(num(thresholds.shareMediumPct()), num(thresholds.daysPerMonthMedium()));
        };
        String caveat = notUsed.isEmpty() ? ""
                : " Share of income not used (%s): unrecognized credits are ≥ %s%% of income, so income may be incomplete."
                        .formatted(String.join(", ", notUsed), num(budgetThresholds.unrecognizedCreditPct()));
        return "Rule GAMBLING: raised by any transaction categorized GAMBLING. Severity %s: %s.%s Thresholds are provisional."
                .formatted(severity, why, caveat);
    }

    private static List<Transaction> ofCategory(List<CategorizedTransaction> transactions, Category category) {
        return transactions.stream().filter(t -> t.category() == category)
                .map(CategorizedTransaction::transaction).toList();
    }

    private static String pct(double value) { return String.format(Locale.ROOT, "%.1f%%", value); }

    private static String trend(double value) { return String.format(Locale.ROOT, "%.1f×", value); }

    private static String num(double value) {
        return value == Math.rint(value) ? Long.toString((long) value) : String.format(Locale.ROOT, "%.1f", value);
    }

    /**
     * Gambling figures in one currency. {@code sharePct} is null without income in that currency; {@code trend} is
     * null without enough dated data, and infinite when nothing was staked in the first third of the period.
     */
    private record CurrencyFigures(String currency, long stakedMinor, long wonMinor, Double sharePct,
                                   boolean incomeMayBeIncomplete, Double trend) {

        static CurrencyFigures of(String currency, List<CategorizedTransaction> all, List<Transaction> stakes,
                                  List<Transaction> winnings, AnalysisPeriod period, long periodDays,
                                  BudgetThresholds budgetThresholds) {
            List<Transaction> staked = inCurrency(stakes, currency);
            long stakedMinor = sum(staked);
            long wonMinor = sum(inCurrency(winnings, currency));
            long incomeMinor = sum(all.stream().filter(t -> t.category().isIncome())
                    .map(CategorizedTransaction::transaction).filter(t -> t.currency().equals(currency)).toList());
            long unrecognizedMinor = sum(all.stream().filter(t -> t.category() == Category.UNKNOWN
                            && t.transaction().direction() == TransactionDirection.CREDIT)
                    .map(CategorizedTransaction::transaction).filter(t -> t.currency().equals(currency)).toList());
            Double share = incomeMinor == 0 ? null : 100.0 * stakedMinor / incomeMinor;
            return new CurrencyFigures(currency, stakedMinor, wonMinor, share,
                    budgetThresholds.incomeMayBeIncomplete(incomeMinor, unrecognizedMinor),
                    trend(staked, period, periodDays));
        }

        // A third of the period: day index i is in the first third when 3i < n, in the last when 3i >= 2n.
        private static Double trend(List<Transaction> staked, AnalysisPeriod period, long periodDays) {
            if (period == null || periodDays < 3) {
                return null;
            }
            long first = 0;
            long last = 0;
            for (Transaction t : staked) {
                if (t.date() == null) {
                    continue;
                }
                long index = ChronoUnit.DAYS.between(period.start(), t.date());
                if (3 * index < periodDays) {
                    first = Math.addExact(first, t.amountMinor());
                } else if (3 * index >= 2 * periodDays) {
                    last = Math.addExact(last, t.amountMinor());
                }
            }
            if (first == 0) {
                return last == 0 ? null : Double.POSITIVE_INFINITY;
            }
            return (double) last / first;
        }

        private static List<Transaction> inCurrency(List<Transaction> transactions, String currency) {
            return transactions.stream().filter(t -> t.currency().equals(currency)).toList();
        }

        private static long sum(List<Transaction> transactions) {
            return transactions.stream().mapToLong(Transaction::amountMinor).reduce(0, Math::addExact);
        }
    }
}
