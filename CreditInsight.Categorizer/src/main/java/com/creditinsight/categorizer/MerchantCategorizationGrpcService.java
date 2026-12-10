package com.creditinsight.categorizer;

import com.creditinsight.categorization.v1.CategorizeMerchantsRequest;
import com.creditinsight.categorization.v1.CategorizeMerchantsResponse;
import com.creditinsight.categorization.v1.Category;
import com.creditinsight.categorization.v1.CategorySource;
import com.creditinsight.categorization.v1.MerchantCategorizationServiceGrpc;
import com.creditinsight.categorization.v1.MerchantCategory;
import io.grpc.stub.StreamObserver;
import org.springframework.stereotype.Service;

@Service
class MerchantCategorizationGrpcService extends MerchantCategorizationServiceGrpc.MerchantCategorizationServiceImplBase {
    @Override
    public void categorizeMerchants(CategorizeMerchantsRequest request,
                                    StreamObserver<CategorizeMerchantsResponse> observer) {
        var response = CategorizeMerchantsResponse.newBuilder();
        for (var descriptor : request.getDescriptorsList()) {
            response.addResults(MerchantCategory.newBuilder()
                    .setDescriptorId(descriptor.getDescriptorId())
                    .setCategory(Category.CATEGORY_UNKNOWN)
                    .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN));
        }
        observer.onNext(response.build());
        observer.onCompleted();
    }
}
