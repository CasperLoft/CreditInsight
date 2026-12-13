package com.creditinsight.analyser.analysis.rules;

import static org.assertj.core.api.Assertions.assertThat;

import java.math.BigDecimal;
import org.junit.jupiter.api.Test;

class AmountsTest {
    @Test
    void formatsAmountsInDanishStyleWithTheCurrencysDecimals() {
        assertThat(Amounts.format(175_050, "DKK")).isEqualTo("1.750,50 DKK");
        assertThat(Amounts.format(-123_456_789, "DKK")).isEqualTo("-1.234.567,89 DKK");
        assertThat(Amounts.format(1_234, "JPY")).isEqualTo("1.234 JPY");
        assertThat(Amounts.formatWhole(new BigDecimal("1267749"), "DKK")).isEqualTo("12.677 DKK");
    }

    @Test
    void formatsFiguresWithADecimalComma() {
        assertThat(Amounts.percent(52.94)).isEqualTo("52,9%");
        assertThat(Amounts.times(3.36)).isEqualTo("3,4 times");
        assertThat(Amounts.number(15)).isEqualTo("15");
        assertThat(Amounts.number(6.08)).isEqualTo("6,1");
        assertThat(Amounts.plural(1, "day", "days")).isEqualTo("1 day");
        assertThat(Amounts.plural(3, "day", "days")).isEqualTo("3 days");
    }
}
