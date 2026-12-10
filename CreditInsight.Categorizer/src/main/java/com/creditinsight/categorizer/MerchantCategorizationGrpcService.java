package com.creditinsight.categorizer;

import com.creditinsight.categorization.v1.CategorizeMerchantsRequest;
import com.creditinsight.categorization.v1.CategorizeMerchantsResponse;
import com.creditinsight.categorization.v1.CategorySource;
import com.creditinsight.categorization.v1.MerchantCategorizationServiceGrpc;
import com.creditinsight.categorization.v1.MerchantCategory;
import com.creditinsight.categorization.v1.MerchantLabel;
import io.grpc.stub.StreamObserver;
import org.springframework.stereotype.Service;

@Service
class MerchantCategorizationGrpcService extends MerchantCategorizationServiceGrpc.MerchantCategorizationServiceImplBase {
    private final MccCategoryLookup lookup;

    MerchantCategorizationGrpcService(MccCategoryLookup lookup) {
        this.lookup = lookup;
    }

    @Override
    public void categorizeMerchants(CategorizeMerchantsRequest request,
                                    StreamObserver<CategorizeMerchantsResponse> observer) {
        var response = CategorizeMerchantsResponse.newBuilder();
        for (var descriptor : request.getDescriptorsList()) {
            var result = MerchantCategory.newBuilder()
                    .setDescriptorId(descriptor.getDescriptorId())
                    .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN)
                    .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                    .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_UNKNOWN);
            if (descriptor.hasMerchantCategoryCode()) {
                var originalCode = descriptor.getMerchantCategoryCode();
                result.setMerchantCategoryCode(originalCode);
                lookup.find(originalCode).ifPresent(match -> {
                    result.setSource(CategorySource.CATEGORY_SOURCE_MCC)
                            .setVisaMccMatch(match.visaMatch())
                            .setMerchantLabel(match.merchantLabel());
                    if (match.merchantLabel() != MerchantLabel.MERCHANT_LABEL_UNKNOWN) {
                        result.setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_MCC);
                    }
                });
            }
            response.addResults(result);
        }
        observer.onNext(response.build());
        observer.onCompleted();
    }
}
